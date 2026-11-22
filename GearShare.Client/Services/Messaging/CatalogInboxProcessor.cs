
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

public sealed class CatalogInboxProcessor(
    ApplicationDbContext db,
    ILogger<CatalogInboxProcessor> logger)
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> utf8Body,
        CancellationToken cancellationToken)
    {
        switch (routingKey)
        {
            case RoutingKeys.CategoryUpserted:
                await ProcessEnvelopeAsync(
                    MessagingJson.DeserializeEnvelope<CategoryUpserted>(
                        utf8Body.Span),
                    MessageTypes.CategoryUpserted,
                    HandleCategoryAsync,
                    cancellationToken);
                break;

            case RoutingKeys.EquipmentUpserted:
                await ProcessEnvelopeAsync(
                    MessagingJson.DeserializeEnvelope<EquipmentUpserted>(
                        utf8Body.Span),
                    MessageTypes.EquipmentUpserted,
                    HandleEquipmentAsync,
                    cancellationToken);
                break;

            case RoutingKeys.CatalogSyncCompleted:
                await ProcessEnvelopeAsync(
                    MessagingJson.DeserializeEnvelope<CatalogSyncCompleted>(
                        utf8Body.Span),
                    MessageTypes.CatalogSyncCompleted,
                    HandleCompletionAsync,
                    cancellationToken);
                break;

            default:
                throw new NotSupportedException(
                    $"No Client handler for routing key '{routingKey}'.");
        }
    }

    private async Task ProcessEnvelopeAsync<TPayload>(
        MessageEnvelope<TPayload> envelope,
        string expectedType,
        Func<MessageEnvelope<TPayload>, CancellationToken, Task> apply,
        CancellationToken cancellationToken)
    {
        if (envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageId == Guid.Empty ||
            envelope.CorrelationId == Guid.Empty ||
            envelope.MessageType != expectedType ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero)
        {
            throw new JsonException(
                $"Invalid v1 envelope for '{expectedType}'.");
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        // Already processed? The event can be acknowledged safely.
        bool alreadyProcessed = await db.InboxMessages.AnyAsync(
            x => x.MessageId == envelope.MessageId,
            cancellationToken);

        if (alreadyProcessed)
        {
            logger.LogInformation(
                "Duplicate event ignored: {MessageId}",
                envelope.MessageId);

            return;
        }

        // Business update and Inbox record use one transaction.
        await apply(envelope, cancellationToken);

        db.InboxMessages.Add(new InboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            MessageType = envelope.MessageType,
            ProcessedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Processed {MessageType} / {MessageId}",
            envelope.MessageType,
            envelope.MessageId);
    }

    private async Task HandleCategoryAsync(
        MessageEnvelope<CategoryUpserted> envelope,
        CancellationToken cancellationToken)
    {
        var value = envelope.Payload;
        ValidateCategory(value);

        var category = await db.EquipmentCategories.FindAsync(
            new object[] { value.CategoryId },
            cancellationToken);

        if (category is null)
        {
            category = new EquipmentCategory
            {
                Id = value.CategoryId
            };

            db.EquipmentCategories.Add(category);
        }

        // Never overwrite a newer catalogue revision.
        if (value.Revision > category.Revision)
        {
            category.Name = value.Name;
            category.Description = value.Description;
            category.IsActive = value.IsActive;
            category.Revision = value.Revision;
            category.UpdatedAtUtc =
                value.UpdatedAtUtc.UtcDateTime;
        }

        await MarkReceivedAsync(
            value.SyncRequestId,
            "Category",
            value.CategoryId,
            cancellationToken);

        // Equipment might have arrived before this category.
        var deferred = await db.DeferredEquipmentUpserts
            .Where(x => x.CategoryId == value.CategoryId)
            .OrderBy(x => x.Revision)
            .ToListAsync(cancellationToken);

        foreach (var pending in deferred)
        {
            var original =
                MessagingJson.DeserializeEnvelope<EquipmentUpserted>(
                    pending.EnvelopeJson);

            ValidateEquipment(original.Payload);

            await ApplyEquipmentAsync(
                original.Payload,
                cancellationToken);

            await MarkReceivedAsync(
                original.Payload.SyncRequestId,
                "Equipment",
                original.Payload.EquipmentId,
                cancellationToken);

            db.DeferredEquipmentUpserts.Remove(pending);
        }
    }

    private async Task HandleEquipmentAsync(
        MessageEnvelope<EquipmentUpserted> envelope,
        CancellationToken cancellationToken)
    {
        var value = envelope.Payload;
        ValidateEquipment(value);

        var equipment = await db.Equipments.FindAsync(
            new object[] { value.EquipmentId },
            cancellationToken);

        if (equipment is null ||
            value.Revision > equipment.Revision)
        {
            var category = await db.EquipmentCategories.FindAsync(
                new object[] { value.CategoryId },
                cancellationToken);

            if (category is null)
            {
                // Save the message instead of repeatedly requeueing it.
                db.DeferredEquipmentUpserts.Add(
                    new DeferredEquipmentUpsert
                    {
                        MessageId = envelope.MessageId,
                        EquipmentId = value.EquipmentId,
                        CategoryId = value.CategoryId,
                        Revision = value.Revision,
                        SyncRequestId = value.SyncRequestId,
                        EnvelopeJson = JsonSerializer.Serialize(
                            envelope,
                            MessagingJson.CreateOptions())
                    });

                logger.LogWarning(
                    "Equipment {EquipmentId} deferred: " +
                    "category {CategoryId} not available yet.",
                    value.EquipmentId,
                    value.CategoryId);

                return;
            }
        }

        await ApplyEquipmentAsync(value, cancellationToken);

        await MarkReceivedAsync(
            value.SyncRequestId,
            "Equipment",
            value.EquipmentId,
            cancellationToken);
    }

    private async Task ApplyEquipmentAsync(
        EquipmentUpserted value,
        CancellationToken cancellationToken)
    {
        var equipment = await db.Equipments.FindAsync(
            new object[] { value.EquipmentId },
            cancellationToken);

        // Ignore stale and repeated entity revisions.
        if (equipment is not null &&
            value.Revision <= equipment.Revision)
        {
            return;
        }

        var category = await db.EquipmentCategories.FindAsync(
            new object[] { value.CategoryId },
            cancellationToken);

        if (category is null)
        {
            throw new InvalidOperationException(
                $"Category {value.CategoryId} is unavailable.");
        }

        if (equipment is null)
        {
            equipment = new Equipment
            {
                Id = value.EquipmentId
            };

            db.Equipments.Add(equipment);
        }

        equipment.Sku = value.Sku;
        equipment.Name = value.Name;
        equipment.Description = value.Description;
        equipment.CategoryId = value.CategoryId;
        equipment.Category = category;
        equipment.DailyPrice = value.DailyPrice;
        equipment.Currency = value.Currency;
        equipment.ImageUrl = value.ImageUrl;
        equipment.IsActive = value.IsActive;
        equipment.Revision = value.Revision;
        equipment.UpdatedAtUtc = value.UpdatedAtUtc.UtcDateTime;
        equipment.LastSyncedAtUtc = DateTime.UtcNow;
    }

    private async Task HandleCompletionAsync(
        MessageEnvelope<CatalogSyncCompleted> envelope,
        CancellationToken cancellationToken)
    {
        var value = envelope.Payload;

        if (value.SyncRequestId == Guid.Empty ||
            value.CategoryCount < 0 ||
            value.EquipmentCount < 0)
        {
            throw new JsonException(
                "Invalid catalogue synchronization counts.");
        }

        var batch = await GetOrCreateBatchAsync(
            value.SyncRequestId,
            cancellationToken);

        if (batch.ExpectedCategoryCount is not null &&
            (batch.ExpectedCategoryCount != value.CategoryCount ||
             batch.ExpectedEquipmentCount != value.EquipmentCount))
        {
            throw new JsonException(
                "Conflicting completion counts for the same batch.");
        }

        batch.ExpectedCategoryCount = value.CategoryCount;
        batch.ExpectedEquipmentCount = value.EquipmentCount;

        RecheckCompletion(batch);
    }

    private async Task MarkReceivedAsync(
        Guid? syncRequestId,
        string entityKind,
        Guid entityId,
        CancellationToken cancellationToken)
    {
        // Normal catalogue updates may not belong to a sync batch.
        if (syncRequestId is null)
        {
            return;
        }

        if (syncRequestId.Value == Guid.Empty)
        {
            throw new JsonException(
                "SyncRequestId cannot be empty.");
        }

        var batch = await GetOrCreateBatchAsync(
            syncRequestId.Value,
            cancellationToken);

        var receipt = await db.CatalogSyncReceipts.FindAsync(
            new object[]
            {
                syncRequestId.Value,
                entityKind,
                entityId
            },
            cancellationToken);

        if (receipt is null)
        {
            db.CatalogSyncReceipts.Add(new CatalogSyncReceipt
            {
                SyncRequestId = syncRequestId.Value,
                EntityKind = entityKind,
                EntityId = entityId
            });

            if (entityKind == "Category")
            {
                batch.ReceivedCategoryCount++;
            }
            else
            {
                batch.ReceivedEquipmentCount++;
            }
        }

        RecheckCompletion(batch);
    }

    private async Task<CatalogSyncBatch> GetOrCreateBatchAsync(
        Guid syncRequestId,
        CancellationToken cancellationToken)
    {
        var batch = await db.CatalogSyncBatches.FindAsync(
            new object[] { syncRequestId },
            cancellationToken);

        if (batch is null)
        {
            batch = new CatalogSyncBatch
            {
                SyncRequestId = syncRequestId
            };

            db.CatalogSyncBatches.Add(batch);
        }

        return batch;
    }

    private static void RecheckCompletion(
        CatalogSyncBatch batch)
    {
        if (batch.ExpectedCategoryCount is not int categories ||
            batch.ExpectedEquipmentCount is not int equipment)
        {
            return;
        }

        if (batch.ReceivedCategoryCount > categories ||
            batch.ReceivedEquipmentCount > equipment)
        {
            throw new JsonException(
                "Received more distinct IDs than the batch declared.");
        }

        if (batch.ReceivedCategoryCount == categories &&
            batch.ReceivedEquipmentCount == equipment)
        {
            batch.CompletedAtUtc ??= DateTime.UtcNow;
        }
    }

    private static void ValidateCategory(
        CategoryUpserted value)
    {
        if (value.CategoryId == Guid.Empty ||
            value.Revision < 1 ||
            string.IsNullOrWhiteSpace(value.Name) ||
            value.Name.Length > 100 ||
            value.Description?.Length >
                ContractRules.CategoryDescriptionMaxLength ||
            value.UpdatedAtUtc.Offset != TimeSpan.Zero)
        {
            throw new JsonException(
                "Invalid CategoryUpserted payload.");
        }
    }

    private static void ValidateEquipment(
        EquipmentUpserted value)
    {
        if (value.EquipmentId == Guid.Empty ||
            value.CategoryId == Guid.Empty ||
            value.Revision < 1 ||
            string.IsNullOrWhiteSpace(value.Sku) ||
            value.Sku.Length > 50 ||
            string.IsNullOrWhiteSpace(value.Name) ||
            value.Name.Length > 150 ||
            value.Description?.Length > 2000 ||
            value.ImageUrl?.Length >
                ContractRules.EquipmentImageUrlMaxLength ||
            value.DailyPrice <= 0 ||
            value.Currency != ContractRules.Currency ||
            value.UpdatedAtUtc.Offset != TimeSpan.Zero)
        {
            throw new JsonException(
                "Invalid EquipmentUpserted payload.");
        }
    }
}