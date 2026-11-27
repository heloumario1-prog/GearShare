using GearShare.Client.Models;
using GearShare.Contracts;

namespace GearShare.Client.Services;

public sealed record CancellationEligibility(
    bool Allowed,
    string Message,
    DateTime? DeadlineUtc);

public sealed class RentalCancellationPolicy
{
    public CancellationEligibility Evaluate(
        RentalBooking booking,
        RentalFulfillment? fulfillment,
        DateTime nowUtc)
    {
        if (booking.Status is not
            (BookingStatus.AwaitingPayment or BookingStatus.Paid))
        {
            return new(false,
                "This booking is not eligible for cancellation.", null);
        }

        if (fulfillment is not null &&
            fulfillment.Status != RentalStatus.NotPickedUp)
        {
            return new(false,
                "Equipment has already been collected. Please contact Admin.",
                null);
        }

        if (booking.ScheduledPickupAtUtc is not DateTime pickupUtc)
        {
            return new(false,
                "The pickup appointment is missing. Contact Admin for assistance.",
                null);
        }

        // The booking detail and cancellation POST both load its inquiry.
        if (booking.Inquiry is null)
        {
            throw new InvalidOperationException(
                "Rental inquiry must be loaded when checking cancellation.");
        }

        int rentalDays = booking.Inquiry.EndDate.DayNumber -
                         booking.Inquiry.StartDate.DayNumber;
        if (rentalDays < 1)
        {
            return new(false, "Invalid rental duration.", null);
        }

        DateTimeOffset confirmedAt = new(
            DateTime.SpecifyKind(booking.ConfirmedAtUtc, DateTimeKind.Utc));
        DateTimeOffset pickupAt = new(
            DateTime.SpecifyKind(pickupUtc, DateTimeKind.Utc));
        DateTimeOffset requestedAt = new(
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));

        DateTimeOffset deadline =
            CancellationWindowRules.DeadlineUtc(confirmedAt, pickupAt, rentalDays);

        bool eligible =
            CancellationWindowRules.CanRequest(
                confirmedAt, pickupAt, rentalDays, requestedAt);

        string notice = rentalDays == 1 ? "12 hours" : "24 hours";

        return eligible
            ? new(true,
                $"You may request cancellation within {notice} after confirmation, before pickup. Admin must approve the request.",
                deadline.UtcDateTime)
            : new(false,
                "The cancellation window has ended or pickup time has arrived. Please contact Admin for assistance.",
                deadline.UtcDateTime);
    }
}
