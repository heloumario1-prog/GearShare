using System.Text.Json;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Models.Messaging;
using GearShare.Contracts;

namespace GearShare.Admin.Services.Messaging;

public sealed class CatalogueEventService(
    ApplicationDbContext context)
{
    public void QueueCategoryUpserted(
        EquipmentCategory category,
        Guid? syncRequestId = null)
    {
        var payload = new CategoryUpserted(
            CategoryId: category.Id,
            Name: category.Name,
            IsActive: category.IsActive,
            Revision: category.Revision,
            UpdatedAtUtc: category.UpdatedAtUtc.ToUniversalTime(),
            Description: category.Description,
            SyncRequestId: syncRequestId);

        QueueMessage(
            MessageTypes.CategoryUpserted,
            RoutingKeys.CategoryUpserted,
            payload,
            syncRequestId ?? Guid.NewGuid());
    }

    public void QueueEquipmentUpserted(
        Equipment equipment,
        Guid? syncRequestId = null)
    {
        var payload = new EquipmentUpserted(
            EquipmentId: equipment.Id,
            Sku: equipment.SKU,
            Name: equipment.Name,
            CategoryId: equipment.CategoryId,
            DailyPrice: equipment.DailyPrice,
            Currency: equipment.Currency,
            IsActive: equipment.IsActive,
            Revision: equipment.Revision,
            UpdatedAtUtc: equipment.UpdatedAtUtc.ToUniversalTime(),
            Description: equipment.Description,
            ImageUrl: equipment.ImageUrl,
            SyncRequestId: syncRequestId);

        QueueMessage(
            MessageTypes.EquipmentUpserted,
            RoutingKeys.EquipmentUpserted,
            payload,
            syncRequestId ?? Guid.NewGuid());
    }

    public void QueueCatalogSyncCompleted(
        Guid syncRequestId,
        int categoryCount,
        int equipmentCount)
    {
        var payload = new CatalogSyncCompleted(
            SyncRequestId: syncRequestId,
            CategoryCount: categoryCount,
            EquipmentCount: equipmentCount);

        QueueMessage(
            MessageTypes.CatalogSyncCompleted,
            RoutingKeys.CatalogSyncCompleted,
            payload,
            syncRequestId);
    }

    public void QueueMessage<TPayload>(
        string messageType,
        string routingKey,
        TPayload payload,
        Guid correlationId,
        DateTimeOffset? occurredAtUtc = null)
    {
        var envelope = MessageEnvelopes.Create(
            messageType,
            payload,
            correlationId,
            occurredAtUtc);

        var outboxMessage = new OutboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            SchemaVersion = envelope.SchemaVersion,
            MessageType = envelope.MessageType,
            Exchange = RabbitMqTopology.EventsExchange,
            RoutingKey = routingKey,

            PayloadJson = JsonSerializer.Serialize(
                envelope,
                MessagingJson.CreateOptions()),

            OccurredAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            CreatedAtUtc = envelope.OccurredAtUtc.UtcDateTime,

            PublishedAtUtc = null,
            AttemptCount = 0,
            NextAttemptAtUtc = null,
            LastError = null
        };

        context.OutboxMessages.Add(outboxMessage);
    }
}