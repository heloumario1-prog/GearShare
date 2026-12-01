using GearShare.Contracts;

namespace GearShare.Client.ViewModels;

/// <summary>One confirmed booking on the customer's Bookings page.</summary>
public sealed record BookingListItem(
    Guid InquiryId,
    Guid BookingId,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal Total,
    string Currency,
    BookingStatus Status,
    RentalStatus? RentalStatus,
    DateTime? ScheduledPickupAtUtc,
    DateTime PaymentDueAtUtc,
    IReadOnlyList<string> Items);
