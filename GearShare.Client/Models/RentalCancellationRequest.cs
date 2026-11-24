
namespace GearShare.Client.Models;

public sealed class RentalCancellationRequest
{
    public Guid BookingId { get; set; }

    public RentalBooking Booking { get; set; } = null!;

    public Guid OutboxMessageId { get; set; }

    public string? Reason { get; set; }

    public DateTime RequestedAtUtc { get; set; }

    public DateTime? RejectedAtUtc { get; set; }

    public string? RejectionReason { get; set; }
}
