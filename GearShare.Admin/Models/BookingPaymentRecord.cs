using System.ComponentModel.DataAnnotations;
using GearShare.Contracts;

namespace GearShare.Admin.Models;

public sealed class BookingPaymentRecord
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Guid PaymentAttemptId { get; set; }
    public Guid MessageId { get; set; }
    public decimal Amount { get; set; }
    [Required, StringLength(3)]
    public string Currency { get; set; } = ContractRules.Currency;
    public PaymentOutcome Outcome { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public bool RequiresReconciliation { get; set; }
    [StringLength(500)]
    public string? ReconciliationReason { get; set; }
}
