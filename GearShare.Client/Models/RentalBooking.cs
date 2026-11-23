
using GearShare.Contracts;

namespace GearShare.Client.Models;

public sealed class RentalBooking
{
    public Guid BookingId { get; set; }

    public Guid InquiryId { get; set; }
    public RentalInquiry Inquiry { get; set; } = null!;

    public Guid OfferId { get; set; }
    public RentalOffer Offer { get; set; } = null!;

    public decimal Total { get; set; }

    public string Currency { get; set; } = "USD";

    public BookingStatus Status { get; set; }
        = BookingStatus.AwaitingPayment;

    public long Revision { get; set; }

    public string? StatusReason { get; set; }

    public DateTime? StatusChangedAtUtc { get; set; }

    public DateTime ConfirmedAtUtc { get; set; }

    public DateTime PaymentDueAtUtc { get; set; }

    public ICollection<RentalBookingLine> Items { get; set; }
        = new List<RentalBookingLine>();
}
