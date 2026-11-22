
namespace GearShare.Client.Models.Messaging;

public sealed class CatalogSyncBatch
{
    public Guid SyncRequestId { get; set; }

    public int ReceivedCategoryCount { get; set; }

    public int ReceivedEquipmentCount { get; set; }

    public int? ExpectedCategoryCount { get; set; }

    public int? ExpectedEquipmentCount { get; set; }

    public DateTime FirstSeenAtUtc { get; set; }
        = DateTime.UtcNow;

    public DateTime? CompletedAtUtc { get; set; }
}
