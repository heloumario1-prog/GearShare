using GearShare.Client.Models;
using GearShare.Client.Services;
using GearShare.Contracts;

namespace GearShare.Client.Tests;

public sealed class RentalCancellationPolicyTests
{
    private static readonly DateTime ConfirmedUtc =
        new(2026, 12, 6, 8, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime PickupUtc =
        new(2026, 12, 8, 8, 0, 0, DateTimeKind.Utc);

    private static RentalBooking Booking(
        int rentalDays = 2,
        BookingStatus status = BookingStatus.Paid,
        DateTime? pickupUtc = null)
    {
        return new RentalBooking
        {
            Status = status,
            ConfirmedAtUtc = ConfirmedUtc,
            ScheduledPickupAtUtc = pickupUtc ?? PickupUtc,
            Inquiry = new RentalInquiry
            {
                StartDate = new DateOnly(2026, 12, 8),
                EndDate = new DateOnly(2026, 12, 8).AddDays(rentalDays)
            }
        };
    }

    [Fact]
    public void MultiDay_DeadlineIs24HoursAfterConfirmation()
    {
        var result = new RentalCancellationPolicy().Evaluate(
            Booking(), null, ConfirmedUtc.AddHours(23));

        Assert.True(result.Allowed);
        Assert.Equal(ConfirmedUtc.AddHours(24), result.DeadlineUtc);
    }

    [Fact]
    public void MultiDay_Exactly24HoursAfterConfirmation_IsBlocked()
    {
        var result = new RentalCancellationPolicy().Evaluate(
            Booking(), null, ConfirmedUtc.AddHours(24));

        Assert.False(result.Allowed);
    }

    [Fact]
    public void OneDay_DeadlineIs12HoursAfterConfirmation()
    {
        var result = new RentalCancellationPolicy().Evaluate(
            Booking(rentalDays: 1), null, ConfirmedUtc.AddHours(11));

        Assert.True(result.Allowed);
        Assert.Equal(ConfirmedUtc.AddHours(12), result.DeadlineUtc);
    }

    [Fact]
    public void OneDay_Exactly12HoursAfterConfirmation_IsBlocked()
    {
        var result = new RentalCancellationPolicy().Evaluate(
            Booking(rentalDays: 1), null, ConfirmedUtc.AddHours(12));

        Assert.False(result.Allowed);
    }

    [Fact]
    public void PickupBeforeWindowEnd_TruncatesDeadline()
    {
        DateTime earlyPickup = ConfirmedUtc.AddHours(5);
        var result = new RentalCancellationPolicy().Evaluate(
            Booking(pickupUtc: earlyPickup),
            null, ConfirmedUtc.AddHours(4));

        Assert.True(result.Allowed);
        Assert.Equal(earlyPickup, result.DeadlineUtc);

        Assert.False(new RentalCancellationPolicy().Evaluate(
            Booking(pickupUtc: earlyPickup), null, earlyPickup).Allowed);
    }

    [Fact]
    public void BeforeConfirmation_IsBlocked()
    {
        Assert.False(new RentalCancellationPolicy().Evaluate(
            Booking(), null, ConfirmedUtc.AddTicks(-1)).Allowed);
    }

    [Fact]
    public void AwaitingPayment_IsEligible()
    {
        Assert.True(new RentalCancellationPolicy().Evaluate(
            Booking(status: BookingStatus.AwaitingPayment),
            null, ConfirmedUtc.AddHours(1)).Allowed);
    }

    [Fact]
    public void CancelledBooking_IsNotEligible()
    {
        Assert.False(new RentalCancellationPolicy().Evaluate(
            Booking(status: BookingStatus.Cancelled),
            null, ConfirmedUtc.AddHours(1)).Allowed);
    }

    [Fact]
    public void PickedUpBooking_IsNotEligible()
    {
        var fulfillment = new RentalFulfillment
        {
            Status = RentalStatus.PickedUp,
            Revision = 1
        };

        Assert.False(new RentalCancellationPolicy().Evaluate(
            Booking(), fulfillment, ConfirmedUtc.AddHours(1)).Allowed);
    }

    [Fact]
    public void MissingPickup_BlocksSelfServiceCancellation()
    {
        var booking = Booking();
        booking.ScheduledPickupAtUtc = null;

        Assert.False(new RentalCancellationPolicy().Evaluate(
            booking, null, ConfirmedUtc.AddHours(1)).Allowed);
    }

    [Fact]
    public void JustBeforeCutoff_EventAndDatabaseUseSameTimestamp()
    {
        var instant = new DateTimeOffset(
            ConfirmedUtc.AddHours(24).AddTicks(-1));

        var decision = new RentalCancellationPolicy().Evaluate(
            Booking(), null, instant.UtcDateTime);

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalCancellationRequested,
            new RentalCancellationRequested(Guid.NewGuid()),
            Guid.NewGuid(),
            occurredAtUtc: instant);

        var recorded = new RentalCancellationRequest
        {
            BookingId = envelope.Payload.BookingId,
            OutboxMessageId = envelope.MessageId,
            RequestedAtUtc = instant.UtcDateTime
        };

        Assert.True(decision.Allowed);
        Assert.Equal(instant, envelope.OccurredAtUtc);
        Assert.Equal(instant.UtcDateTime, recorded.RequestedAtUtc);
    }
}
