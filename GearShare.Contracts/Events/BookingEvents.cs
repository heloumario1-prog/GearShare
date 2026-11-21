namespace GearShare.Contracts;

// Revision is the INITIAL booking status revision; later changes must increase it.
public sealed record RentalBookingConfirmed(
    Guid InquiryId,
    Guid OfferId,
    Guid BookingId,
    decimal Total,
    string Currency,
    DateTimeOffset PaymentDueAtUtc,
    long Revision);

public sealed record RentalBookingRejected(
    Guid InquiryId,
    Guid OfferId,
    string Reason);

public sealed record RentalCancellationRequested(
    Guid BookingId,
    string? Reason);

public sealed record RentalCancellationRejected(
    Guid BookingId,
    string Reason);

public sealed record BookingStatusChanged(
    Guid BookingId,
    BookingStatus Status,
    long Revision,
    string? Reason);
