using System.Text.Json;
using GearShare.Contracts;
using Xunit;

namespace GearShare.Contracts.Tests;

public sealed class CancellationWindowAndWithdrawalContractTests
{
    private static readonly DateTimeOffset Confirmed =
        new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1, 12)]
    [InlineData(2, 24)]
    [InlineData(7, 24)]
    public void CancellationWindow_DependsOnRentalLength(
        int days, int expectedHours)
    {
        var pickup = Confirmed.AddDays(3);
        Assert.Equal(Confirmed.AddHours(expectedHours),
            CancellationWindowRules.DeadlineUtc(Confirmed, pickup, days));
    }

    [Fact]
    public void EarlierPickupWinsOverTimeWindow()
    {
        var pickup = Confirmed.AddHours(8);
        Assert.Equal(pickup,
            CancellationWindowRules.DeadlineUtc(Confirmed, pickup, 2));
    }

    [Fact]
    public void DeadlineIsExclusive_AndRequestsCannotPredateConfirmation()
    {
        var pickup = Confirmed.AddDays(3);
        Assert.True(CancellationWindowRules.CanRequest(
            Confirmed, pickup, 2, Confirmed.AddHours(24).AddTicks(-1)));
        Assert.False(CancellationWindowRules.CanRequest(
            Confirmed, pickup, 2, Confirmed.AddHours(24)));
        Assert.False(CancellationWindowRules.CanRequest(
            Confirmed, pickup, 2, Confirmed.AddTicks(-1)));
    }

    [Fact]
    public void WithdrawalRequest_RoundTripsStrictMessageEnvelope()
    {
        Guid inquiryId = Guid.NewGuid();
        Guid offerId = Guid.NewGuid();
        var message = MessageEnvelopes.Create(
            MessageTypes.RentalReservationWithdrawalRequested,
            new RentalReservationWithdrawalRequested(inquiryId, offerId),
            inquiryId, Confirmed);

        string json = JsonSerializer.Serialize(
            message, MessagingJson.CreateOptions());
        var restored = MessagingJson
            .DeserializeEnvelope<RentalReservationWithdrawalRequested>(json);

        Assert.Equal(message.MessageId, restored.MessageId);
        Assert.Equal(inquiryId, restored.Payload.InquiryId);
        Assert.Equal(offerId, restored.Payload.OfferId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithdrawalResponse_RoundTripsStrictMessageEnvelope(
        bool withdrawn)
    {
        Guid inquiryId = Guid.NewGuid();
        var message = MessageEnvelopes.Create(
            MessageTypes.RentalReservationWithdrawalResolved,
            new RentalReservationWithdrawalResolved(
                inquiryId, Guid.NewGuid(), withdrawn, "Admin decision."),
            inquiryId, Confirmed);

        string json = JsonSerializer.Serialize(
            message, MessagingJson.CreateOptions());
        var restored = MessagingJson
            .DeserializeEnvelope<RentalReservationWithdrawalResolved>(json);

        Assert.Equal(withdrawn, restored.Payload.Withdrawn);
    }
}
