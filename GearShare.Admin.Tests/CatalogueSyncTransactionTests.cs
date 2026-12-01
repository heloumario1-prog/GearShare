using GearShare.Admin.Models;
using GearShare.Admin.Services;
using GearShare.Admin.Services.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class CatalogueSyncTransactionTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    [Fact]
    public async Task Full_sync_emits_one_snapshot_with_matching_completion_counts()
    {
        var category = new EquipmentCategory { Id = Guid.NewGuid(), Name = "Sync " + Guid.NewGuid().ToString("N"), Revision = 4 };
        var equipment = new Equipment { Id = Guid.NewGuid(), SKU = "S" + Guid.NewGuid().ToString("N"), Name = "Snapshot unit", Category = category, TotalQuantity = 3, DailyPrice = 8m, Revision = 7 };
        await using (var seed = sql.Context()) { seed.Add(equipment); await seed.SaveChangesAsync(); }

        var syncId = Guid.NewGuid();
        var request = new CatalogSyncRequested(syncId);
        var envelope = MessageEnvelopes.Create(MessageTypes.CatalogSyncRequested, request, syncId);
        await using (var db = sql.Context())
        {
            var events = new CatalogueEventService(db);
            var processor = new AdminInboxProcessor(db,
                new CatalogueSyncService(db, events), events,
                new RentalOfferService(new SimulatedSupplierAdapter(new EquipmentAvailabilityService(db), db), db),
                new BookingAcceptanceService(db, events), new BookingPaymentService(db, events),
                new BookingCancellationService(db, events),
                new BookingWithdrawalService(db, events),
                NullLogger<AdminInboxProcessor>.Instance);
            await processor.ProcessAsync(MessageTypes.CatalogSyncRequested,
                System.Text.Json.JsonSerializer.Serialize(envelope, MessagingJson.CreateOptions()));
        }

        await using var verify = sql.Context();
        var batch = await verify.OutboxMessages.Where(m => m.CorrelationId == syncId).ToListAsync();
        var categories = batch.Where(m => m.MessageType == MessageTypes.CategoryUpserted)
            .Select(m => MessagingJson.DeserializeEnvelope<CategoryUpserted>(m.PayloadJson).Payload).ToList();
        var equipmentEvents = batch.Where(m => m.MessageType == MessageTypes.EquipmentUpserted)
            .Select(m => MessagingJson.DeserializeEnvelope<EquipmentUpserted>(m.PayloadJson).Payload).ToList();
        var completed = MessagingJson.DeserializeEnvelope<CatalogSyncCompleted>(
            Assert.Single(batch, m => m.MessageType == MessageTypes.CatalogSyncCompleted).PayloadJson).Payload;
        Assert.Contains(categories, x => x.CategoryId == category.Id && x.Revision == 4);
        Assert.Contains(equipmentEvents, x => x.EquipmentId == equipment.Id && x.Revision == 7);
        Assert.Equal(categories.Select(x => x.CategoryId).Distinct().Count(), completed.CategoryCount);
        Assert.Equal(equipmentEvents.Select(x => x.EquipmentId).Distinct().Count(), completed.EquipmentCount);
        Assert.Single(await verify.InboxMessages.Where(m => m.MessageId == envelope.MessageId).ToListAsync());
    }
}
