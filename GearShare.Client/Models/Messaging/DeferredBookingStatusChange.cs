
namespace GearShare.Client.Models.Messaging;

public sealed class DeferredBookingStatusChange
{
    public Guid MessageId { get; set; }

    public Guid BookingId { get; set; }

    public long Revision { get; set; }

    public string EnvelopeJson { get; set; } = string.Empty;

    public DateTime ReceivedAtUtc { get; set; }

    // Invalid deferred events are retained for investigation
    // instead of blocking the booking confirmation.
    public DateTime? QuarantinedAtUtc { get; set; }

    public string? QuarantineReason { get; set; }
}
