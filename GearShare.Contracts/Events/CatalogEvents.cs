namespace GearShare.Contracts;

public sealed record CatalogSyncRequested(Guid SyncRequestId);

// Nullable descriptions and SyncRequestId may be omitted from JSON.
public sealed record CategoryUpserted(
    Guid CategoryId,
    string Name,
    bool IsActive,
    long Revision,
    DateTimeOffset UpdatedAtUtc,
    string? Description = null,
    Guid? SyncRequestId = null);

// Optional descriptive fields are placed after all required fields.
public sealed record EquipmentUpserted(
    Guid EquipmentId,
    string Sku,
    string Name,
    Guid CategoryId,
    decimal DailyPrice,
    string Currency,
    bool IsActive,
    long Revision,
    DateTimeOffset UpdatedAtUtc,
    string? Description = null,
    string? ImageUrl = null,
    Guid? SyncRequestId = null);

// Counts represent distinct category/equipment IDs emitted for this request,
// including inactive records, not just active or successfully updated rows.
public sealed record CatalogSyncCompleted(
    Guid SyncRequestId,
    int CategoryCount,
    int EquipmentCount);
