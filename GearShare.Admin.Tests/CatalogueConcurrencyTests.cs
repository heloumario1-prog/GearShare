using GearShare.Admin.Models;
using GearShare.Admin.Services.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class CatalogueConcurrencyTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Stale_catalogue_mutation_cannot_commit_duplicate_revision_or_outbox(bool equipmentEntity, bool deactivate)
    {
        var category = new EquipmentCategory { Id = Guid.NewGuid(), Name = "Concurrent " + Guid.NewGuid().ToString("N") };
        var equipment = new Equipment { Id = Guid.NewGuid(), SKU = "S" + Guid.NewGuid().ToString("N"), Name = "Camera", Category = category, TotalQuantity = 4, DailyPrice = 10m };
        await using (var seed = sql.Context()) { seed.Add(equipment); await seed.SaveChangesAsync(); }

        await using var first = sql.Context();
        await using var stale = sql.Context();
        var firstCategory = await first.EquipmentCategories.SingleAsync(c => c.Id == category.Id);
        var staleCategory = await stale.EquipmentCategories.SingleAsync(c => c.Id == category.Id);
        Equipment? firstEquipment = null, staleEquipment = null;
        if (equipmentEntity)
        {
            firstEquipment = await first.Equipment.SingleAsync(e => e.Id == equipment.Id);
            staleEquipment = await stale.Equipment.SingleAsync(e => e.Id == equipment.Id);
        }

        if (equipmentEntity)
        {
            firstEquipment!.Name = "First update";
            firstEquipment.IsActive = !deactivate;
            firstEquipment.Revision++;
            new CatalogueEventService(first).QueueEquipmentUpserted(firstEquipment);
        }
        else
        {
            firstCategory.Name = "First update " + Guid.NewGuid().ToString("N");
            firstCategory.IsActive = !deactivate;
            firstCategory.Revision++;
            new CatalogueEventService(first).QueueCategoryUpserted(firstCategory);
        }
        await first.SaveChangesAsync();

        if (equipmentEntity)
        {
            staleEquipment!.Name = "Stale update";
            staleEquipment.Revision++;
            new CatalogueEventService(stale).QueueEquipmentUpserted(staleEquipment);
        }
        else
        {
            staleCategory.Description = "Stale update";
            staleCategory.Revision++;
            new CatalogueEventService(stale).QueueCategoryUpserted(staleCategory);
        }
        await using var transaction = await stale.Database.BeginTransactionAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
        await transaction.RollbackAsync();

        await using var verify = sql.Context();
        var revisions = equipmentEntity
            ? await GetEquipmentRevisions(verify, equipment.Id)
            : await GetCategoryRevisions(verify, category.Id);
        Assert.Equal(new long[] { 2 }, revisions);
    }

    private static async Task<long[]> GetEquipmentRevisions(GearShare.Admin.Data.ApplicationDbContext db, Guid id) =>
        (await db.OutboxMessages.Where(m => m.MessageType == MessageTypes.EquipmentUpserted).ToListAsync())
        .Select(m => MessagingJson.DeserializeEnvelope<EquipmentUpserted>(m.PayloadJson).Payload)
        .Where(p => p.EquipmentId == id).Select(p => p.Revision).ToArray();

    private static async Task<long[]> GetCategoryRevisions(GearShare.Admin.Data.ApplicationDbContext db, Guid id) =>
        (await db.OutboxMessages.Where(m => m.MessageType == MessageTypes.CategoryUpserted).ToListAsync())
        .Select(m => MessagingJson.DeserializeEnvelope<CategoryUpserted>(m.PayloadJson).Payload)
        .Where(p => p.CategoryId == id).Select(p => p.Revision).ToArray();
}
