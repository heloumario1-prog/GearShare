using System.Data;
using GearShare.Admin.Data;
using GearShare.Admin.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services.Messaging;

public sealed class AdminInboxProcessor(
    ApplicationDbContext context,
    CatalogueSyncService catalogueSyncService,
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

                var envelope = MessagingJson
                    .DeserializeEnvelope<CatalogSyncRequested>(
                        payloadJson);

                await ProcessCatalogueSyncAsync(
                    envelope,
                    cancellationToken);

                break;

            default:
                throw new NotSupportedException(
                    $"Unsupported message type: {messageType}");
        }
    }

    private async Task ProcessCatalogueSyncAsync(
        MessageEnvelope<CatalogSyncRequested> envelope,
        CancellationToken cancellationToken)
    {
        if (envelope.MessageId == Guid.Empty ||
            envelope.CorrelationId == Guid.Empty ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != MessageTypes.CatalogSyncRequested ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero ||
            envelope.Payload is null ||
            envelope.Payload.SyncRequestId == Guid.Empty)
        {
            throw new ArgumentException(
                "Invalid catalogue synchronization envelope.");
        }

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

        await catalogueSyncService.QueueFullCatalogueAsync(
            envelope.Payload,
            cancellationToken);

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
            "Processed catalogue synchronization request {SyncRequestId}.",
            envelope.Payload.SyncRequestId);
    }
}