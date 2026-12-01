using System.Data;
using GearShare.Admin.Data;
using GearShare.Admin.Models.Messaging;
using GearShare.Admin.Services;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services.Messaging;

public sealed class AdminInboxProcessor(
    ApplicationDbContext context,
    CatalogueSyncService catalogueSyncService,
    CatalogueEventService catalogueEventService,
    RentalOfferService rentalOfferService,
    BookingAcceptanceService bookingAcceptanceService,
    BookingPaymentService bookingPaymentService,
    BookingCancellationService bookingCancellationService,
    BookingWithdrawalService bookingWithdrawalService,
    ILogger<AdminInboxProcessor> logger)
{
    public async Task ProcessAsync(
        string messageType,
        string payloadJson,
        CancellationToken cancellationToken = default)
    {
        switch (messageType)
        {
            case MessageTypes.CatalogSyncRequested:
                {
                    var envelope = MessagingJson
                        .DeserializeEnvelope<CatalogSyncRequested>(
                            payloadJson);

                    ValidateEnvelope(envelope, messageType);

                    if (envelope.Payload.SyncRequestId == Guid.Empty)
                    {
                        throw new ArgumentException(
                            "Invalid catalogue synchronization request ID.");
                    }

                    await ProcessOnceAsync(
                        envelope,
                        () => catalogueSyncService.QueueFullCatalogueAsync(
                            envelope.Payload,
                            cancellationToken),
                        cancellationToken);

                    break;
                }

            case MessageTypes.RentalInquiryRequested:
                {
                    var envelope = MessagingJson
                        .DeserializeEnvelope<RentalInquiryRequested>(
                            payloadJson);

                    ValidateEnvelope(envelope, messageType);

                    if (envelope.Payload.InquiryId == Guid.Empty)
                    {
                        throw new ArgumentException(
                            "Invalid rental inquiry ID.");
                    }

                    await ProcessOnceAsync(
                        envelope,
                        () => ProcessRentalInquiryAsync(
                            envelope,
                            cancellationToken),
                        cancellationToken);

                    break;
                }
            case MessageTypes.RentalOfferAccepted:
                {
                    var envelope = MessagingJson
                        .DeserializeEnvelope<RentalOfferAccepted>(
                            payloadJson);

                    ValidateEnvelope(envelope, messageType);

                    await ProcessOnceAsync(
                        envelope,
                        () => bookingAcceptanceService.ProcessAsync(
                            envelope,
                            cancellationToken),
                        cancellationToken);

                    break;
                }
            case MessageTypes.PaymentResultRecorded:
                {
                    var envelope = MessagingJson
                        .DeserializeEnvelope<PaymentResultRecorded>(
                            payloadJson);

                    ValidateEnvelope(envelope, messageType);

                    await ProcessOnceAsync(
                        envelope,
                        () => bookingPaymentService.ProcessAsync(
                            envelope,
                            cancellationToken),
                        cancellationToken);

                    break;
                }

            case MessageTypes.RentalCancellationRequested:
                {
                    var envelope = MessagingJson.DeserializeEnvelope<RentalCancellationRequested>(payloadJson);
                    ValidateEnvelope(envelope, messageType);
                    await ProcessOnceAsync(envelope,
                        () => bookingCancellationService.ProcessAsync(envelope, cancellationToken),
                        cancellationToken);
                    break;
                }

            case MessageTypes.RentalReservationWithdrawalRequested:
                {
                    var envelope = MessagingJson
                        .DeserializeEnvelope<RentalReservationWithdrawalRequested>(
                            payloadJson);

                    ValidateEnvelope(envelope, messageType);

                    await ProcessOnceAsync(
                        envelope,
                        () => bookingWithdrawalService.ProcessAsync(
                            envelope, cancellationToken),
                        cancellationToken);
                    break;
                }

            default:
                throw new NotSupportedException(
                    $"Unsupported message type: {messageType}");
        }
    }

    private static void ValidateEnvelope<TPayload>(
        MessageEnvelope<TPayload> envelope,
        string expectedMessageType)
    {
        if (envelope.MessageId == Guid.Empty ||
            envelope.CorrelationId == Guid.Empty ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != expectedMessageType ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero ||
            envelope.Payload is null)
        {
            throw new ArgumentException(
                "Invalid message envelope.");
        }
    }

    private async Task ProcessOnceAsync<TPayload>(
        MessageEnvelope<TPayload> envelope,
        Func<Task> handler,
        CancellationToken cancellationToken)
    {
        await using var transaction =
            await context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        var alreadyProcessed = await context.InboxMessages
            .AnyAsync(
                m => m.MessageId == envelope.MessageId,
                cancellationToken);

        if (alreadyProcessed)
        {
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation(
                "Ignoring duplicate Inbox message {MessageId}.",
                envelope.MessageId);

            return;
        }

        await handler();

        // Persist operational notice atomically with business changes and Inbox deduplication.
        var title = envelope.MessageType switch
        {
            MessageTypes.RentalInquiryRequested => "Customer rental inquiry received",
            MessageTypes.RentalOfferAccepted => "Customer accepted a rental offer",
            MessageTypes.PaymentResultRecorded => "Customer payment result received",
            MessageTypes.RentalCancellationRequested => "Customer cancellation request received",
            MessageTypes.RentalReservationWithdrawalRequested => "Customer withdrawal request received",
            _ => null
        };
        if (title != null)
            context.Notifications.Add(new GearShare.Admin.Models.StaffNotification
            {
                Id = envelope.MessageId, Title = title, CreatedAtUtc = DateTime.UtcNow
            });

        context.InboxMessages.Add(new InboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            MessageType = envelope.MessageType,
            ProcessedAtUtc = DateTime.UtcNow
        });

        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Processed Inbox message {MessageId} of type {MessageType}.",
            envelope.MessageId,
            envelope.MessageType);
    }

    private async Task ProcessRentalInquiryAsync(
        MessageEnvelope<RentalInquiryRequested> envelope,
        CancellationToken cancellationToken)
    {
        var decision = await rentalOfferService.PrepareAsync(
            envelope.Payload,
            cancellationToken);

        if (decision.Offer is not null)
        {
            catalogueEventService.QueueMessage(
                MessageTypes.RentalOfferPrepared,
                RoutingKeys.RentalOfferPrepared,
                decision.Offer,
                envelope.CorrelationId);

            logger.LogInformation(
                "Rental offer {OfferId} prepared for inquiry {InquiryId}.",
                decision.Offer.OfferId,
                envelope.Payload.InquiryId);

            return;
        }

        if (decision.Rejection is not null)
        {
            catalogueEventService.QueueMessage(
                MessageTypes.RentalInquiryRejected,
                RoutingKeys.RentalInquiryRejected,
                decision.Rejection,
                envelope.CorrelationId);

            logger.LogInformation(
                "Rental inquiry {InquiryId} rejected.",
                envelope.Payload.InquiryId);

            return;
        }

        throw new InvalidOperationException(
            "Rental inquiry produced neither an offer nor a rejection.");
    }
}
