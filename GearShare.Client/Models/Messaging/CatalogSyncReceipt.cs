
namespace GearShare.Client.Models.Messaging;

public sealed class CatalogSyncReceipt
{
    public Guid SyncRequestId { get; set; }

    public string EntityKind { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    public DateTime ReceivedAtUtc { get; set; }
        = DateTime.UtcNow;
}
