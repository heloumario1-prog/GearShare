namespace GearShare.Contracts;

public sealed record PaymentResultRecorded(
    Guid BookingId,
    Guid PaymentAttemptId,
    PaymentOutcome Outcome,
    decimal Amount,
    string Currency,
    string? TransactionReference = null);

// Rental status revisions and booking status revisions are independent streams.
public sealed record RentalStatusChanged(
    Guid BookingId,
    RentalStatus Status,
    long Revision,
    DateTimeOffset ChangedAtUtc);
