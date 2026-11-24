namespace GearShare.Contracts;

// Admin's immutable confirmation snapshot of the exact accepted offer lines.
public sealed record ConfirmedBookingItem(
    Guid EquipmentId,
    int Quantity,
    decimal DailyRate,
    decimal LineTotal);

// Revision is the INITIAL booking status revision; later changes must increase it.
public sealed record RentalBookingConfirmed(
    Guid InquiryId,
    Guid OfferId,
    Guid BookingId,
    decimal Total,
    string Currency,
    DateTimeOffset PaymentDueAtUtc,
    long Revision,
    IReadOnlyList<ConfirmedBookingItem> ConfirmedItems,
    DateTimeOffset? ScheduledPickupAtUtc = null);

public sealed record RentalBookingRejected(
    Guid InquiryId,
    Guid OfferId,
    string Reason);

public sealed record RentalCancellationRequested(
    Guid BookingId,
    string? Reason = null);

public sealed record RentalCancellationRejected(
    Guid BookingId,
    string Reason);

public sealed record BookingStatusChanged(
    Guid BookingId,
    BookingStatus Status,
    long Revision,
    string? Reason = null);
