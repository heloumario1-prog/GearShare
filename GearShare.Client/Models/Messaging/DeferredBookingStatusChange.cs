
namespace GearShare.Client.Models.Messaging;

public sealed class DeferredBookingStatusChange
{
    public Guid MessageId { get; set; }

    public Guid BookingId { get; set; }

    public long Revision { get; set; }

    public string EnvelopeJson { get; set; } = string.Empty;

    public DateTime ReceivedAtUtc { get; set; }
}
