
namespace GearShare.Client.Models.Messaging;

public sealed class DeferredEquipmentUpsert
{
    public Guid MessageId { get; set; }

    public Guid EquipmentId { get; set; }

    public Guid CategoryId { get; set; }

    public long Revision { get; set; }

    public Guid? SyncRequestId { get; set; }

    public string EnvelopeJson { get; set; } = string.Empty;

    public DateTime DeferredAtUtc { get; set; }
        = DateTime.UtcNow;
}
