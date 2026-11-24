using System.Text.Json;
using System.Text.Json.Nodes;
using GearShare.Contracts;
using Xunit;

namespace GearShare.Contracts.Tests;

public sealed class MessagingJsonTests
{
    private static readonly JsonSerializerOptions Options =
        MessagingJson.CreateOptions();

    [Fact]
    public void Missing_payment_outcome_throws_instead_of_defaulting_to_succeeded()
    {
        JsonObject json = CreatePaymentJson();
        json["payload"]!.AsObject().Remove("outcome");

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<MessageEnvelope<PaymentResultRecorded>>(
                json.ToJsonString(), Options));
    }

    [Fact]
    public void Quoted_payment_amount_is_rejected()
    {
        JsonObject json = CreatePaymentJson();
        json["payload"]!["amount"] = "75.50";

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<MessageEnvelope<PaymentResultRecorded>>(
                json.ToJsonString(), Options));
    }

    [Fact]
    public void Numeric_payment_outcome_is_rejected()
    {
        JsonObject json = CreatePaymentJson();
        json["payload"]!["outcome"] = 0;

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<MessageEnvelope<PaymentResultRecorded>>(
                json.ToJsonString(), Options));
    }

    [Fact]
    public void Valid_payment_round_trips()
    {
        JsonObject json = CreatePaymentJson();

        var parsed = JsonSerializer.Deserialize<MessageEnvelope<PaymentResultRecorded>>(
            json.ToJsonString(), Options);

        Assert.NotNull(parsed);
        Assert.Equal(PaymentOutcome.Succeeded, parsed.Payload.Outcome);
        Assert.Equal(75.50m, parsed.Payload.Amount);
    }

    [Fact]
    public void Missing_confirmed_items_is_rejected()
    {
        var booking = new RentalBookingConfirmed(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            75.50m, "USD", DateTimeOffset.UtcNow.AddMinutes(30),
            1,
            new[] { new ConfirmedBookingItem(Guid.NewGuid(), 1, 75.50m, 75.50m) });

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalBookingConfirmed, booking, Guid.NewGuid());

        var json = JsonNode.Parse(JsonSerializer.Serialize(envelope, Options))!
            .AsObject();
        json["payload"]!.AsObject().Remove("confirmedItems");

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<MessageEnvelope<RentalBookingConfirmed>>(
                json.ToJsonString(), Options));
    }

    [Fact]
    public void Customer_phone_may_be_omitted()
    {
        var inquiry = new RentalInquiryRequested(
            Guid.NewGuid(), "customer-123", "Example Customer",
            "customer@example.com", new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 3),
            new[] { new RentalInquiryItem(Guid.NewGuid(), 1) });

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalInquiryRequested, inquiry, Guid.NewGuid());

        var json = JsonNode.Parse(JsonSerializer.Serialize(envelope, Options))!
            .AsObject();
        json["payload"]!.AsObject().Remove("customerPhone");
        json["payload"]!.AsObject().Remove("customerNotes");

        var parsed = JsonSerializer.Deserialize<MessageEnvelope<RentalInquiryRequested>>(
            json.ToJsonString(), Options);

        Assert.NotNull(parsed);
        Assert.Null(parsed.Payload.CustomerPhone);
        Assert.Null(parsed.Payload.CustomerNotes);
        Assert.Single(parsed.Payload.Items);
    }

    [Fact]
    public void Null_payload_is_rejected()
    {
        JsonObject json = CreatePaymentJson();
        json["payload"] = null;

        Assert.Throws<JsonException>(() =>
            MessagingJson.DeserializeEnvelope<PaymentResultRecorded>(
                json.ToJsonString()));
    }

    [Fact]
    public void Null_payload_is_rejected_from_utf8_rabbitmq_body()
    {
        JsonObject json = CreatePaymentJson();
        json["payload"] = null;

        byte[] body = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());

        Assert.Throws<JsonException>(() =>
            MessagingJson.DeserializeEnvelope<PaymentResultRecorded>(
                body));
    }

    [Fact]
    public void Null_inquiry_item_is_rejected()
    {
        var inquiry = new RentalInquiryRequested(
            Guid.NewGuid(), "customer-123", "Example Customer",
            "customer@example.com", new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 3),
            new[] { new RentalInquiryItem(Guid.NewGuid(), 1) });

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalInquiryRequested, inquiry, Guid.NewGuid());

        JsonObject json = JsonNode.Parse(
            JsonSerializer.Serialize(envelope, Options))!.AsObject();
        json["payload"]!["items"]!.AsArray()[0] = null;

        Assert.Throws<JsonException>(() =>
            MessagingJson.DeserializeEnvelope<RentalInquiryRequested>(
                json.ToJsonString()));
    }

    [Fact]
    public void Null_offer_missing_item_is_rejected()
    {
        var offer = new RentalOfferPrepared(
            Guid.NewGuid(), Guid.NewGuid(),
            DateTimeOffset.UtcNow.AddMinutes(15),
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3),
            "USD", 75.50m,
            new[] { new RentalOfferItem(Guid.NewGuid(), 1, 1, 37.75m, 75.50m) },
            new[] { new RentalMissingItem(Guid.NewGuid(), 1, "Unavailable") });

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalOfferPrepared, offer, Guid.NewGuid());

        JsonObject json = JsonNode.Parse(
            JsonSerializer.Serialize(envelope, Options))!.AsObject();
        json["payload"]!["missingItems"]!.AsArray()[0] = null;

        Assert.Throws<JsonException>(() =>
            MessagingJson.DeserializeEnvelope<RentalOfferPrepared>(
                json.ToJsonString()));
    }

    [Fact]
    public void Null_confirmed_booking_item_is_rejected()
    {
        var booking = new RentalBookingConfirmed(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            75.50m, "USD", DateTimeOffset.UtcNow.AddMinutes(30),
            1,
            new[] { new ConfirmedBookingItem(Guid.NewGuid(), 1, 37.75m, 75.50m) });

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalBookingConfirmed, booking, Guid.NewGuid());

        JsonObject json = JsonNode.Parse(
            JsonSerializer.Serialize(envelope, Options))!.AsObject();
        json["payload"]!["confirmedItems"]!.AsArray()[0] = null;

        Assert.Throws<JsonException>(() =>
            MessagingJson.DeserializeEnvelope<RentalBookingConfirmed>(
                json.ToJsonString()));
    }

    [Fact]
    public void CallerSuppliedUtcEnvelopeTimestampIsPreserved()
    {
        var timestamp = new DateTimeOffset(
            2026, 12, 7, 7, 59, 59, TimeSpan.Zero);

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalCancellationRequested,
            new RentalCancellationRequested(Guid.NewGuid()),
            Guid.NewGuid(),
            occurredAtUtc: timestamp);

        Assert.Equal(timestamp, envelope.OccurredAtUtc);
    }

    [Fact]
    public void CallerSuppliedNonUtcEnvelopeTimestampIsRejected()
    {
        var nonUtc = new DateTimeOffset(
            2026, 12, 7, 9, 59, 59, TimeSpan.FromHours(2));

        Assert.Throws<ArgumentException>(() =>
            MessageEnvelopes.Create(
                MessageTypes.RentalCancellationRequested,
                new RentalCancellationRequested(Guid.NewGuid()),
                Guid.NewGuid(),
                occurredAtUtc: nonUtc));
    }

    private static JsonObject CreatePaymentJson()
    {
        var payment = new PaymentResultRecorded(
            Guid.NewGuid(), Guid.NewGuid(), PaymentOutcome.Succeeded,
            75.50m, "USD");

        var envelope = MessageEnvelopes.Create(
            MessageTypes.PaymentResultRecorded, payment, Guid.NewGuid());

        return JsonNode.Parse(JsonSerializer.Serialize(envelope, Options))!
            .AsObject();
    }
}
