
namespace GearShare.Client.Models;

public sealed class RentalInquiry
{
    public Guid InquiryId { get; set; }

    // Used to prevent repeat form submissions.
    public Guid SubmissionToken { get; set; }

    public string CustomerId { get; set; } = string.Empty;

    public string CustomerName { get; set; } = string.Empty;

    public string CustomerEmail { get; set; } = string.Empty;

    public string? CustomerPhone { get; set; }

    public string? CustomerNotes { get; set; }

    public DateOnly StartDate { get; set; }

    // Exclusive end date.
    public DateOnly EndDate { get; set; }

    public decimal EstimatedTotal { get; set; }

    public string Currency { get; set; } = "USD";

    public string Status { get; set; } = "PendingOffer";

    public string? RejectionReason { get; set; }

    public string? BookingRejectionReason { get; set; }

    public Guid OutboxMessageId { get; set; }

    public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<RentalInquiryLine> Items { get; set; }
        = new List<RentalInquiryLine>();
}