
using GearShare.Contracts;

namespace GearShare.Client.Models;

public sealed class RentalFulfillmentHistoryEntry
{
    public Guid MessageId { get; set; }

    public Guid BookingId { get; set; }

    public RentalFulfillment Fulfillment { get; set; } = null!;

    public RentalStatus Status { get; set; }

    public long Revision { get; set; }

    public DateTime ChangedAtUtc { get; set; }

    public DateTime RecordedAtUtc { get; set; }
}
