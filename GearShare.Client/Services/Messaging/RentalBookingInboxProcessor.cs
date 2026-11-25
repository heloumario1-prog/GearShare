
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;
using GearShare.Client.Services;

namespace GearShare.Client.Services.Messaging;
public sealed class RentalBookingInboxProcessor(
    ApplicationDbContext db,
    BookingStatusInboxProcessor statusProcessor,
    RentalStatusInboxProcessor rentalStatusProcessor,
    ILogger<RentalBookingInboxProcessor> logger)

{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        switch (routingKey)
        {
            case RoutingKeys.RentalBookingConfirmed:
                await ProcessEnvelopeAsync(
                    MessagingJson.DeserializeEnvelope<RentalBookingConfirmed>(
                        body.Span),
                    MessageTypes.RentalBookingConfirmed,
                    HandleConfirmedAsync,
                    cancellationToken);
                break;

            case RoutingKeys.RentalBookingRejected:
                await ProcessEnvelopeAsync(
                    MessagingJson.DeserializeEnvelope<RentalBookingRejected>(
                        body.Span),
                    MessageTypes.RentalBookingRejected,
                    HandleRejectedAsync,
                    cancellationToken);
                break;

            default:
                throw new NotSupportedException(
                    $"Unsupported booking event: {routingKey}");
        }
    }

    private async Task ProcessEnvelopeAsync<T>(
        MessageEnvelope<T> envelope,
        string expectedType,
        Func<MessageEnvelope<T>, CancellationToken, Task> handler,
        CancellationToken ct)
    {
        Guid inquiryId = envelope.Payload switch
        {
            RentalBookingConfirmed confirmed => confirmed.InquiryId,
            RentalBookingRejected rejected => rejected.InquiryId,
            _ => Guid.Empty
        };

        if (envelope.MessageId == Guid.Empty ||
            inquiryId == Guid.Empty ||
            envelope.CorrelationId != inquiryId ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != expectedType ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero)
        {
            throw new JsonException(
                "Invalid rental booking event envelope.");
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(ct);

        if (envelope.Payload is RentalBookingConfirmed confirmedBooking)
        {
            if (confirmedBooking.BookingId == Guid.Empty)
                throw new JsonException("Invalid confirmed booking ID.");

            // Same transaction-scoped lock as BookingStatusInboxProcessor.
            // Status can either commit its deferral first, or observe our
            // committed booking; it cannot fall between those two states.
            await BookingInboxLock.AcquireAsync(db, confirmedBooking.BookingId, ct);
        }

        if (await db.InboxMessages.AnyAsync(
            x => x.MessageId == envelope.MessageId, ct))
        {
            logger.LogInformation(
                "Duplicate booking event ignored: {MessageId}",
                envelope.MessageId);

            return;
        }

        await handler(envelope, ct);

        db.InboxMessages.Add(new InboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            MessageType = envelope.MessageType,
            ProcessedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation(
            "Processed booking event {Type} / {MessageId}",
            expectedType,
            envelope.MessageId);
    }

    private async Task HandleConfirmedAsync(
        MessageEnvelope<RentalBookingConfirmed> envelope,
        CancellationToken ct)
    {
        var value = envelope.Payload;

        var inquiry = await db.RentalInquiries
            .Include(x => x.Items)
            .SingleOrDefaultAsync(
                x => x.InquiryId == value.InquiryId, ct);

        if (inquiry is null)
        {
            throw new JsonException(
                "Booking confirmation references an unknown inquiry.");
        }

        var offer = await db.RentalOffers
            .Include(x => x.OfferedItems)
            .SingleOrDefaultAsync(
                x => x.OfferId == value.OfferId &&
                     x.InquiryId == value.InquiryId,
                ct);

        if (offer is null)
        {
            throw new JsonException(
                "Booking confirmation references an unknown offer.");
        }

        ValidateConfirmation(value, envelope.OccurredAtUtc, offer);

        var existing = await db.RentalBookings
            .SingleOrDefaultAsync(
                x => x.InquiryId == value.InquiryId, ct);

        if (existing is not null)
        {
            // Different MessageId, but the same confirmed booking.
            // The immutable booking details must remain unchanged.
            if (existing.BookingId != value.BookingId ||
                existing.OfferId != value.OfferId ||
                existing.Total != value.Total ||
                existing.Currency != value.Currency ||
                existing.PaymentDueAtUtc != value.PaymentDueAtUtc.UtcDateTime ||
                existing.ScheduledPickupAtUtc != value.ScheduledPickupAtUtc?.UtcDateTime)
            {
                throw new JsonException(
                    "Conflicting booking confirmation.");
            }

            logger.LogInformation(
                "Existing booking {BookingId} preserved.",
                existing.BookingId);

            return;
        }

        if (inquiry.Status is not
            ("OfferAcceptancePending" or "WithdrawalPending") ||
            offer.AcceptedAtUtc is null)
        {
            throw new JsonException(
                "Booking confirmation has no accepted offer.");
        }

        var inquiryItems = inquiry.Items.ToDictionary(
            x => x.EquipmentId);

        var booking = new RentalBooking
        {
            BookingId = value.BookingId,
            InquiryId = value.InquiryId,
            Inquiry = inquiry,
            OfferId = value.OfferId,
            Total = value.Total,
            Currency = value.Currency,
            Status = BookingStatus.AwaitingPayment,
            Revision = value.Revision,
            ConfirmedAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            PaymentDueAtUtc = value.PaymentDueAtUtc.UtcDateTime,
            ScheduledPickupAtUtc = value.ScheduledPickupAtUtc?.UtcDateTime,

            Items = value.ConfirmedItems
                .Select(x =>
                {
                    var original = inquiryItems[x.EquipmentId];

                    return new RentalBookingLine
                    {
                        EquipmentId = x.EquipmentId,
                        EquipmentName = original.EquipmentName,
                        EquipmentSku = original.EquipmentSku,
                        Quantity = x.Quantity,
                        DailyRate = x.DailyRate,
                        LineTotal = x.LineTotal
                    };
                })
                .ToList()
        };

        db.RentalBookings.Add(booking);

        inquiry.Status = "BookingConfirmed";
        inquiry.BookingRejectionReason = null;

        await statusProcessor.ReplayDeferredAsync(
            booking,
            ct);

        // If booking status replay made the booking Paid,
        // also recover any early pickup/return events.
        await rentalStatusProcessor.ReplayDeferredAsync(
            booking,
            ct);

        logger.LogInformation(
            "Booking {BookingId} confirmed for inquiry {InquiryId}. " +
            "Payment due at {Deadline}.",
            booking.BookingId,
            booking.InquiryId,
            booking.PaymentDueAtUtc);
    }

    private async Task HandleRejectedAsync(
        MessageEnvelope<RentalBookingRejected> envelope,
        CancellationToken ct)
    {
        var value = envelope.Payload;

        if (value.InquiryId == Guid.Empty ||
            value.OfferId == Guid.Empty ||
            string.IsNullOrWhiteSpace(value.Reason) ||
            value.Reason.Length > 1000)
        {
            throw new JsonException(
                "Invalid booking rejection payload.");
        }

        var inquiry = await db.RentalInquiries
            .SingleOrDefaultAsync(
                x => x.InquiryId == value.InquiryId, ct);

        var offer = await db.RentalOffers
            .SingleOrDefaultAsync(
                x => x.OfferId == value.OfferId &&
                     x.InquiryId == value.InquiryId, ct);

        if (inquiry is null || offer is null)
        {
            throw new JsonException(
                "Booking rejection references an unknown inquiry or offer.");
        }

        bool bookingExists = await db.RentalBookings.AnyAsync(
            x => x.InquiryId == value.InquiryId, ct);

        if (bookingExists || inquiry.Status == "BookingConfirmed")
        {
            // An older rejection cannot undo a confirmed booking.
            logger.LogWarning(
                "Stale rejection ignored for inquiry {InquiryId}.",
                value.InquiryId);

            return;
        }

        if (inquiry.Status == "Withdrawn")
        {
            // A late rejection of an accepted offer cannot undo a
            // withdrawal already confirmed by Admin.
            logger.LogInformation(
                "Stale booking rejection ignored after withdrawal {InquiryId}.",
                inquiry.InquiryId);
            return;
        }

        if (inquiry.Status == "BookingRejected")
        {
            // A semantic duplicate may have a new MessageId.
            if (inquiry.BookingRejectionReason != value.Reason)
            {
                throw new JsonException(
                    "Conflicting booking rejection reason.");
            }

            return;
        }

        if (inquiry.Status is not
            ("OfferAcceptancePending" or "WithdrawalPending") ||
            offer.AcceptedAtUtc is null)
        {
            throw new JsonException(
                "Booking rejection has no accepted offer.");
        }

        inquiry.Status = "BookingRejected";
        inquiry.BookingRejectionReason = value.Reason.Trim();

        logger.LogInformation(
            "Booking rejected for inquiry {InquiryId}: {Reason}",
            inquiry.InquiryId,
            value.Reason);
    }

    private static void ValidateConfirmation(
        RentalBookingConfirmed value,
        DateTimeOffset eventTime,
        RentalOffer offer)
    {
        if (value.InquiryId == Guid.Empty ||
            value.BookingId == Guid.Empty ||
            value.OfferId == Guid.Empty ||
            value.Revision < 1 ||
            value.Currency != ContractRules.Currency ||
            value.Currency != offer.Currency ||
            value.Total <= 0 ||
            value.Total != offer.Total ||
            value.PaymentDueAtUtc.Offset != TimeSpan.Zero ||
            value.PaymentDueAtUtc <= eventTime ||
            value.ConfirmedItems.Count == 0 ||
            value.ConfirmedItems.Count != offer.OfferedItems.Count
            )
        {
            throw new JsonException(
                "Invalid booking identity, total, revision, or deadline.");
        }

        if (value.ScheduledPickupAtUtc is DateTimeOffset pickup)
        {
            if (pickup.Offset != TimeSpan.Zero ||
                pickup <= eventTime ||
                DateOnly.FromDateTime(
                    RentalPickupTime.ToLebanon(pickup.UtcDateTime))
                    != offer.StartDate)
            {
                throw new JsonException(
                    "Scheduled pickup must be a future UTC timestamp " +
                    "on the confirmed rental start date in Lebanon.");
            }
        }

        int rentalDays = offer.EndDate.DayNumber -
                         offer.StartDate.DayNumber;

        if (rentalDays <= 0)
        {
            throw new JsonException(
                "Offer contains an invalid rental period.");
        }

        var offerItems = offer.OfferedItems.ToDictionary(
            x => x.EquipmentId);

        var seen = new HashSet<Guid>();
        decimal calculatedTotal = 0;

        try
        {
            foreach (var item in value.ConfirmedItems)
            {
                if (item.EquipmentId == Guid.Empty ||
                    !seen.Add(item.EquipmentId) ||
                    !offerItems.TryGetValue(
                        item.EquipmentId, out var offered) ||
                    item.Quantity != offered.OfferedQuantity ||
                    item.DailyRate != offered.DailyRate ||
                    item.LineTotal != offered.LineTotal ||
                    item.Quantity <= 0 ||
                    item.DailyRate <= 0)
                {
                    throw new JsonException(
                        "Confirmed items do not match the accepted offer.");
                }

                decimal expectedLine = checked(
                    item.DailyRate * item.Quantity * rentalDays);

                if (item.LineTotal != expectedLine)
                {
                    throw new JsonException(
                        "Confirmed line total is invalid.");
                }

                calculatedTotal = checked(
                    calculatedTotal + item.LineTotal);
            }
        }
        catch (OverflowException ex)
        {
            throw new JsonException(
                "Booking monetary calculation overflow.", ex);
        }

        if (calculatedTotal != value.Total)
        {
            throw new JsonException(
                "Confirmed booking total does not match its items.");
        }
    }
}
