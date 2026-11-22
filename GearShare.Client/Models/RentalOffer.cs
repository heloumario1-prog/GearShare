
namespace GearShare.Client.Models;

public sealed class RentalOffer
{
    public Guid OfferId { get; set; }

    public Guid InquiryId { get; set; }

    public RentalInquiry Inquiry { get; set; } = null!;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public decimal Total { get; set; }

    public string Currency { get; set; } = "USD";

    public DateTime ReceivedAtUtc { get; set; }
        = DateTime.UtcNow;

    public DateTime? AcceptedAtUtc { get; set; }

    public ICollection<RentalOfferLine> OfferedItems
    { get; set; } = new List<RentalOfferLine>();

    public ICollection<RentalOfferMissingLine> MissingItems
    { get; set; } = new List<RentalOfferMissingLine>();
}
