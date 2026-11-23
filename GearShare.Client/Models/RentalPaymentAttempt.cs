
using GearShare.Contracts;

namespace GearShare.Client.Models;

public sealed class RentalPaymentAttempt
{
    public Guid PaymentAttemptId { get; set; }

    public Guid BookingId { get; set; }

    public RentalBooking Booking { get; set; } = null!;

    public Guid OutboxMessageId { get; set; }

    // Dummy gateway result, NOT Admin's payment decision.
    public PaymentOutcome Outcome { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "USD";

    public DateTime CreatedAtUtc { get; set; }
}
