using GearShare.Client.Models;
using GearShare.Client.Services;
using GearShare.Contracts;
using Microsoft.Extensions.Options;

namespace GearShare.Client.Tests;

public sealed class RentalCancellationPolicyTests
{
    private static readonly DateTime PickupUtc =
        new(2026, 12, 8, 8, 0, 0, DateTimeKind.Utc);

    private static RentalCancellationPolicy CreatePolicy()
    {
        return new RentalCancellationPolicy(
            Options.Create(new CancellationPolicyOptions
            {
                MinimumNoticeHours = 24
            }));
    }

    private static RentalBooking Booking(
        BookingStatus status = BookingStatus.Paid,
        DateTime? pickup = null)
    {
        return new RentalBooking
        {
            Status = status,
            ScheduledPickupAtUtc = pickup ?? PickupUtc
        };
    }

    [Fact]
    public void BeforeDeadline_AllowsCancellation()
    {
        var result = CreatePolicy().Evaluate(
            Booking(),
            null,
            PickupUtc.AddHours(-25));

        Assert.True(result.Allowed);
    }

    [Fact]
    public void ExactlyAtDeadline_BlocksCancellation()
    {
        var result = CreatePolicy().Evaluate(
            Booking(),
            null,
            PickupUtc.AddHours(-24));

        Assert.False(result.Allowed);
    }

    [Fact]
    public void AfterDeadline_BlocksCancellation()
    {
        var result = CreatePolicy().Evaluate(
            Booking(),
            null,
            PickupUtc.AddHours(-23));

        Assert.False(result.Allowed);
    }

    [Fact]
    public void AlreadyPickedUp_BlocksCancellation()
    {
        var fulfillment = new RentalFulfillment
        {
            Status = RentalStatus.PickedUp,
            Revision = 1
        };

        var result = CreatePolicy().Evaluate(
            Booking(),
            fulfillment,
            PickupUtc.AddHours(-48));

        Assert.False(result.Allowed);
    }

    [Fact]
    public void AwaitingPayment_BeforeDeadline_IsEligible()
    {
        var result = CreatePolicy().Evaluate(
            Booking(BookingStatus.AwaitingPayment),
            null,
            PickupUtc.AddHours(-48));

        Assert.True(result.Allowed);
    }

    [Fact]
    public void CancelledBooking_IsNotEligible()
    {
        var result = CreatePolicy().Evaluate(
            Booking(BookingStatus.Cancelled),
            null,
            PickupUtc.AddHours(-48));

        Assert.False(result.Allowed);
    }

    [Fact]
    public void MissingPickupTime_BlocksSelfServiceCancellation()
    {
        var booking = Booking();
        booking.ScheduledPickupAtUtc = null;

        var result = CreatePolicy().Evaluate(
            booking,
            null,
            PickupUtc.AddHours(-48));

        Assert.False(result.Allowed);
    }

    [Fact]
    public void JustBeforeCutoff_RecordedRequestAndEnvelopeShareSameUtcInstant()
    {
        var instant = new DateTimeOffset(
            PickupUtc.AddHours(-24).AddTicks(-1));

        var decision = CreatePolicy().Evaluate(
            Booking(), null, instant.UtcDateTime);

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalCancellationRequested,
            new RentalCancellationRequested(Guid.NewGuid()),
            Guid.NewGuid(),
            occurredAtUtc: instant);

        var recordedRequest = new RentalCancellationRequest
        {
            BookingId = envelope.Payload.BookingId,
            OutboxMessageId = envelope.MessageId,
            RequestedAtUtc = instant.UtcDateTime
        };

        Assert.True(decision.Allowed);
        Assert.Equal(instant, envelope.OccurredAtUtc);
        Assert.Equal(instant.UtcDateTime, recordedRequest.RequestedAtUtc);
        Assert.Equal(recordedRequest.RequestedAtUtc,
            envelope.OccurredAtUtc.UtcDateTime);
    }

    [Fact]
    public void CutoffIsExactlyTwentyFourHoursBeforePickup()
    {
        var result = CreatePolicy().Evaluate(
            Booking(),
            null,
            PickupUtc.AddHours(-48));

        Assert.Equal(
            PickupUtc.AddHours(-24),
            result.DeadlineUtc);
    }
}