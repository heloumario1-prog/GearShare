using GearShare.Client.Models;
using GearShare.Contracts;
using Microsoft.Extensions.Options;

namespace GearShare.Client.Services;

public sealed class CancellationPolicyOptions
{
    public int MinimumNoticeHours { get; set; } = 24;
}

public sealed record CancellationEligibility(
    bool Allowed,
    string Message,
    DateTime? DeadlineUtc);

public sealed class RentalCancellationPolicy
{
    private readonly TimeSpan _minimumNotice;

    public RentalCancellationPolicy(
        IOptions<CancellationPolicyOptions> options)
    {
        int hours = options.Value.MinimumNoticeHours;

        if (hours < 0 || hours > 720)
        {
            throw new InvalidOperationException(
                "Cancellation notice hours must be between 0 and 720.");
        }

        _minimumNotice = TimeSpan.FromHours(hours);
    }

    public CancellationEligibility Evaluate(
        RentalBooking booking,
        RentalFulfillment? fulfillment,
        DateTime nowUtc)
    {
        if (booking.Status is not
            (BookingStatus.AwaitingPayment or BookingStatus.Paid))
        {
            return new(
                false,
                "This booking is not eligible for cancellation.",
                null);
        }

        if (fulfillment is not null &&
            fulfillment.Status != RentalStatus.NotPickedUp)
        {
            return new(
                false,
                "Equipment has already been collected. " +
                "Please contact Admin for assistance.",
                null);
        }

        if (booking.ScheduledPickupAtUtc is not DateTime pickupUtc)
        {
            return new(
                false,
                "The pickup appointment has not been confirmed. " +
                "Please contact Admin to request cancellation.",
                null);
        }

        DateTime deadlineUtc = pickupUtc - _minimumNotice;

        if (nowUtc >= deadlineUtc)
        {
            return new(
                false,
                "The self-service cancellation deadline has passed. " +
                "Please contact Admin for assistance.",
                deadlineUtc);
        }

        return new(
            true,
            "You can request cancellation. " +
            "Admin must approve the request.",
            deadlineUtc);
    }
}