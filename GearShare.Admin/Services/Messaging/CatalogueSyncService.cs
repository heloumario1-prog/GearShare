using GearShare.Admin.Data;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services.Messaging;

public sealed class CatalogueSyncService(
    ApplicationDbContext context,
    CatalogueEventService catalogueEventService)
{
    public async Task QueueFullCatalogueAsync(
        CatalogSyncRequested request,
        CancellationToken cancellationToken = default)
    {
        if (request.SyncRequestId == Guid.Empty)
        {
            throw new ArgumentException(
                "The catalogue synchronization request ID cannot be empty.",
                nameof(request));
        }

        var categories = await context.EquipmentCategories
            .AsNoTracking()
            .OrderBy(c => c.Id)
            .ToListAsync(cancellationToken);

        var equipment = await context.Equipment
            .AsNoTracking()
            .OrderBy(e => e.Id)
            .ToListAsync(cancellationToken);

        foreach (var category in categories)
        {
            catalogueEventService.QueueCategoryUpserted(
                category,
                request.SyncRequestId);
        }

        foreach (var item in equipment)
        {
            catalogueEventService.QueueEquipmentUpserted(
                item,
                request.SyncRequestId);
        }

        catalogueEventService.QueueCatalogSyncCompleted(
            request.SyncRequestId,
            categories.Count,
            equipment.Count);
    }
}