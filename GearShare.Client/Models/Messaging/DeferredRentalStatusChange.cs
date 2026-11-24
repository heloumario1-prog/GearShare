namespace GearShare.Client.Models.Messaging;

public sealed class DeferredRentalStatusChange
{
    public Guid MessageId { get; set; }

    public Guid BookingId { get; set; }

    public long Revision { get; set; }

    public string EnvelopeJson { get; set; } = string.Empty;

    public DateTime ReceivedAtUtc { get; set; }

    public DateTime? QuarantinedAtUtc { get; set; }

    public string? QuarantineReason { get; set; }
}