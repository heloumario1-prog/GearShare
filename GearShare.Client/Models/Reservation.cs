
using System.ComponentModel.DataAnnotations;
using GearShare.Client.Models.Enums;

namespace GearShare.Client.Models;

public class Reservation
{
    public Guid ReservationId { get; set; }

    [Required]
    public string CustomerId { get; set; } = string.Empty;

    [Required]
    [StringLength(150)]
    public string CustomerFullName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string CustomerEmail { get; set; } = string.Empty;

    [Required]
    [Phone]
    [StringLength(30)]
    public string CustomerPhoneNumber { get; set; } = string.Empty;

    public Guid EquipmentId { get; set; }

    public Equipment Equipment { get; set; } = null!;

    [Range(1, int.MaxValue)]
    public int Quantity { get; set; } = 1;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    [Range(typeof(decimal), "0.01", "99999999.99")]
    public decimal EstimatedDailyRate { get; set; }

    [Range(typeof(decimal), "0", "99999999.99")]
    public decimal EstimatedTotal { get; set; }

    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string EstimatedCurrency { get; set; } = "USD";

    public decimal? ApprovedDailyRate { get; set; }

    public decimal? ApprovedTotal { get; set; }

    [StringLength(3)]
    public string? ApprovedCurrency { get; set; }

    public ReservationStatus Status { get; set; }
        = ReservationStatus.Requested;

    public PaymentStatus PaymentStatus { get; set; }
        = PaymentStatus.Unpaid;

    public RentalStatus RentalStatus { get; set; }
        = RentalStatus.NotPickedUp;

    public long ReservationRevision { get; set; }

    public DateTime CreatedAtUtc { get; set; }
        = DateTime.UtcNow;

    public DateTime? CancellationRequestedAtUtc { get; set; }

    [StringLength(500)]
    public string? DecisionReason { get; set; }
}
