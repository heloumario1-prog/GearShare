using System.Text.Json;
using System.Text.Json.Serialization;

namespace GearShare.Contracts;

public static class MessagingJson
{
    private static readonly JsonSerializerOptions ReadOptions = CreateOptions();

    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            // Wire properties are camelCase and must match case-sensitively.
            PropertyNameCaseInsensitive = false,
            NumberHandling = JsonNumberHandling.Strict,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true
        };

        options.Converters.Add(new JsonStringEnumConverter(
            namingPolicy: null,
            allowIntegerValues: false));

        return options;
    }

    // All consumers must use one of these two entry points rather than
    // calling JsonSerializer.Deserialize<MessageEnvelope<TPayload>> directly.
    // The generic Payload property and collection elements require explicit
    // null checks, even with RespectNullableAnnotations enabled.
    public static MessageEnvelope<TPayload> DeserializeEnvelope<TPayload>(
        string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var envelope = JsonSerializer.Deserialize<MessageEnvelope<TPayload>>(
            json, ReadOptions);

        return ValidateEnvelope(envelope);
    }

    // RabbitMQ delivers UTF-8 message bodies; this overload avoids decoding
    // the body into a string before validation.
    public static MessageEnvelope<TPayload> DeserializeEnvelope<TPayload>(
        ReadOnlySpan<byte> utf8Json)
    {
        var envelope = JsonSerializer.Deserialize<MessageEnvelope<TPayload>>(
            utf8Json, ReadOptions);

        return ValidateEnvelope(envelope);
    }

    private static MessageEnvelope<TPayload> ValidateEnvelope<TPayload>(
        MessageEnvelope<TPayload>? envelope)
    {
        if (envelope is null)
        {
            throw new JsonException("Message envelope must not be null.");
        }

        if (envelope.Payload is null)
        {
            throw new JsonException("Message envelope payload must not be null.");
        }

        // A JSON array may deserialize with null elements despite the
        // non-nullable element annotations on IReadOnlyList<T>.
        switch (envelope.Payload)
        {
            case RentalInquiryRequested inquiry:
                RequireNonNullItems(inquiry.Items, "items");
                break;

            case RentalOfferPrepared offer:
                RequireNonNullItems(offer.OfferedItems, "offeredItems");
                RequireNonNullItems(offer.MissingItems, "missingItems");
                break;

            case RentalInquiryRejected rejected:
                RequireNonNullItems(rejected.MissingItems, "missingItems");
                break;

            case RentalBookingConfirmed booking:
                RequireNonNullItems(booking.ConfirmedItems, "confirmedItems");
                break;
        }

        return envelope;
    }

    private static void RequireNonNullItems<TItem>(
        IReadOnlyList<TItem>? items,
        string propertyName) where TItem : class
    {
        if (items is null)
        {
            throw new JsonException($"'{propertyName}' must not be null.");
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] is null)
            {
                throw new JsonException(
                    $"'{propertyName}[{i}]' must not be null.");
            }
        }
    }
}
