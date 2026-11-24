
using System.Text.Json;
using GearShare.Client.Services.Messaging;
using GearShare.Contracts;
using Xunit;

namespace GearShare.Client.Tests;

public sealed class BookingLifecycleRulesTests
{
    [Fact]
    public void AwaitingPayment_CanBecomePaid()
    {
        Assert.True(BookingLifecycleRules.ShouldApply(
            BookingStatus.AwaitingPayment, 1,
            BookingStatus.Paid, 2));
    }

    [Fact]
    public void AwaitingPayment_CanBecomeExpired()
    {
        Assert.True(BookingLifecycleRules.ShouldApply(
            BookingStatus.AwaitingPayment, 1,
            BookingStatus.Expired, 2));
    }

    [Fact]
    public void AwaitingPayment_CanBecomeCancelled()
    {
        Assert.True(BookingLifecycleRules.ShouldApply(
            BookingStatus.AwaitingPayment, 1,
            BookingStatus.Cancelled, 2));
    }

    [Fact]
    public void StaleRevision_IsIgnored()
    {
        Assert.False(BookingLifecycleRules.ShouldApply(
            BookingStatus.Expired, 2,
            BookingStatus.Paid, 1));
    }

    [Fact]
    public void SameRevision_AndSameStatus_IsIgnored()
    {
        Assert.False(BookingLifecycleRules.ShouldApply(
            BookingStatus.Paid, 2,
            BookingStatus.Paid, 2,
            "Payment accepted",
            "Payment accepted",
            hasRecordedStatusChange: true));
    }

    [Fact]
    public void SameRevision_DifferentStatus_IsRejected()
    {
        Assert.Throws<JsonException>(() =>
            BookingLifecycleRules.ShouldApply(
                BookingStatus.Expired, 2,
                BookingStatus.Paid, 2));
    }

    [Fact]
    public void SameRevision_DifferentReason_IsRejected()
    {
        Assert.Throws<JsonException>(() =>
            BookingLifecycleRules.ShouldApply(
                BookingStatus.Paid, 2,
                BookingStatus.Paid, 2,
                "Payment accepted",
                "Different confirmation",
                hasRecordedStatusChange: true));
    }

    [Fact]
    public void ExpiredBooking_CannotBecomePaid()
    {
        Assert.Throws<JsonException>(() =>
            BookingLifecycleRules.ShouldApply(
                BookingStatus.Expired, 2,
                BookingStatus.Paid, 3));
    }

    [Fact]
    public void CancelledBooking_CannotBecomePaid()
    {
        Assert.Throws<JsonException>(() =>
            BookingLifecycleRules.ShouldApply(
                BookingStatus.Cancelled, 2,
                BookingStatus.Paid, 3));
    }

    [Fact]
    public void PaidBooking_CanBeCancelled()
    {
        Assert.True(BookingLifecycleRules.ShouldApply(
            BookingStatus.Paid, 2,
            BookingStatus.Cancelled, 3));
    }

    [Fact]
    public void InvalidRevision_IsRejected()
    {
        Assert.Throws<JsonException>(() =>
            BookingLifecycleRules.ShouldApply(
                BookingStatus.AwaitingPayment, 1,
                BookingStatus.Paid, 0));
    }

    [Fact]
    public void ReasonNormalization_RemovesWhitespace()
    {
        Assert.Equal(
            "Payment accepted",
            BookingLifecycleRules.Normalize(
                "   Payment accepted   "));
    }
}
