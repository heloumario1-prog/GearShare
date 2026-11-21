namespace GearShare.Contracts;

public sealed record CatalogSyncRequested(Guid SyncRequestId);

public sealed record CategoryUpserted(
    Guid CategoryId,
    string Name,
    string? Description,
    bool IsActive,
    long Revision,
    DateTimeOffset UpdatedAtUtc,
    Guid? SyncRequestId);

public sealed record EquipmentUpserted(
    Guid EquipmentId,
    string Sku,
    string Name,
    string? Description,
    Guid CategoryId,
    decimal DailyPrice,
    string Currency,
    string? ImageUrl,
    bool IsActive,
    long Revision,
    DateTimeOffset UpdatedAtUtc,
    Guid? SyncRequestId);

// Counts represent distinct category/equipment IDs emitted for this request,
// including inactive records, not just active or successfully updated rows.
public sealed record CatalogSyncCompleted(
    Guid SyncRequestId,
    int CategoryCount,
    int EquipmentCount);
