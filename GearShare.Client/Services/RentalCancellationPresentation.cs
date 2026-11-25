using GearShare.Client.Models;
using GearShare.Contracts;

namespace GearShare.Client.Services;

// Keep this decision independent of message arrival order.
// The Razor details page uses it to choose its cancellation notice.
public enum CancellationRequestDisplayState
{
    Pending,
    Rejected,
    Approved,
    BookingExpired,
    PaymentFailed
}

public static class RentalCancellationPresentation
{
    public static CancellationRequestDisplayState GetState(
        RentalBooking booking,
        RentalCancellationRequest request)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(request);

        // A terminal booking outcome is authoritative even if the
        // matching cancellation resolution has not arrived yet.
        if (booking.Status == BookingStatus.Expired)
        {
            return CancellationRequestDisplayState.BookingExpired;
        }

        if (booking.Status == BookingStatus.Cancelled &&
            string.Equals(
                booking.StatusReason?.Trim(),
                "Payment failed.",
                StringComparison.OrdinalIgnoreCase))
        {
            return CancellationRequestDisplayState.PaymentFailed;
        }

        if (request.RejectedAtUtc.HasValue)
        {
            return CancellationRequestDisplayState.Rejected;
        }

        if (booking.Status == BookingStatus.Cancelled)
        {
            return CancellationRequestDisplayState.Approved;
        }

        return CancellationRequestDisplayState.Pending;
    }
}
