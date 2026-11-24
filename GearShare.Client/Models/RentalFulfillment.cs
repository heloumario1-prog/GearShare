
using GearShare.Contracts;

namespace GearShare.Client.Models;

public sealed class RentalFulfillment
{
    public Guid BookingId { get; set; }

    public RentalBooking Booking { get; set; } = null!;

    public RentalStatus Status { get; set; }
        = RentalStatus.NotPickedUp;

    // Independent of RentalBooking.Revision.
    public long Revision { get; set; }

    public DateTime? ChangedAtUtc { get; set; }

    // SQL Server optimistic concurrency.
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
