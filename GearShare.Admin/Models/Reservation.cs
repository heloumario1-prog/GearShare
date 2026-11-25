using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GearShare.Contracts;

namespace GearShare.Admin.Models
{
    public class Reservation
    {
        public Guid Id { get; set; }
        public Guid? AcceptedOfferId { get; set; }
        public RentalOffer? AcceptedOffer { get; set; }
        public BookingStatus? BookingStatus { get; set; }
        public long BookingRevision { get; set; }
        public DateTimeOffset? PaymentDueAtUtc { get; set; }
        [Display(Name = "Scheduled pickup")]
        public DateTimeOffset? ScheduledPickupAtUtc { get; set; }
        public Guid? CancellationRequestMessageId { get; set; }
        public Guid? CancellationCorrelationId { get; set; }
        public DateTimeOffset? CancellationRequestedAtUtc { get; set; }
        [StringLength(1000)]
        public string? CancellationRequestReason { get; set; }
        public DateTimeOffset? CancellationDecidedAtUtc { get; set; }
        [StringLength(1000)]
        public string? CancellationDecisionReason { get; set; }
        [StringLength(450)]
        public string? CancellationReviewedByUserId { get; set; }

        [Required]
        [StringLength(450)]
        public string CustomerId { get; set; } = string.Empty;

        [Required]
        [StringLength(150)]
        [Display(Name = "Customer name")]
        public string CustomerName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        [Display(Name = "Customer email")]
        public string CustomerEmail { get; set; } = string.Empty;

        [DataType(DataType.Date)]
        [Display(Name = "Start date")]
        public DateOnly StartDate { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Return date")]
        public DateOnly EndDate { get; set; }

        public ReservationStatus Status { get; set; }
            = ReservationStatus.Requested;

        [Required]
        [RegularExpression("^USD$")]
        [StringLength(3)]
        public string Currency { get; set; } = "USD";

        [StringLength(2000)]
        [DataType(DataType.MultilineText)]
        [Display(Name = "Customer notes")]
        public string? CustomerNotes { get; set; }

        [StringLength(1000)]
        [DataType(DataType.MultilineText)]
        [Display(Name = "Decision reason")]
        public string? DecisionReason { get; set; }

        [StringLength(450)]
        public string? ReviewedByUserId { get; set; }

        public DateTimeOffset CreatedAtUtc { get; set; }

        public DateTimeOffset? ReviewedAtUtc { get; set; }

        public DateTimeOffset? CancelledAtUtc { get; set; }

        // Set during approval, using Admin's authoritative prices.
        public decimal? ApprovedTotal { get; set; }

        // Detect conflicting updates by different users.
        [Timestamp]
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public ICollection<ReservationItem> Items { get; set; }
            = new List<ReservationItem>();

        [NotMapped]
        public int RentalDays =>
            Math.Max(0, EndDate.DayNumber - StartDate.DayNumber);
    }
}
