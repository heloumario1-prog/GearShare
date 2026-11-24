namespace GearShare.Contracts;

// The envelope is part of the wire contract. Keep it stable in schema v1.
public sealed record MessageEnvelope<TPayload>
{
    public required Guid MessageId { get; init; }
    public required Guid CorrelationId { get; init; }
    public required int SchemaVersion { get; init; }
    public required DateTimeOffset OccurredAtUtc { get; init; }
    public required string MessageType { get; init; }
    public required TPayload Payload { get; init; }
}

public static class MessageEnvelopes
{
    // Create ONCE before persisting the serialized envelope in the Outbox.
    // Retries must reuse the same MessageId, CorrelationId and JSON payload.
    public static MessageEnvelope<TPayload> Create<TPayload>(
        string messageType, TPayload payload, Guid correlationId,
        DateTimeOffset? occurredAtUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(messageType);
        ArgumentNullException.ThrowIfNull(payload);

        if (correlationId == Guid.Empty)
        {
            throw new ArgumentException(
                "CorrelationId must not be empty.", nameof(correlationId));
        }

        if (occurredAtUtc.HasValue &&
            occurredAtUtc.Value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException(
                "OccurredAtUtc must have a zero UTC offset.",
                nameof(occurredAtUtc));
        }

        return new MessageEnvelope<TPayload>
        {
            MessageId = Guid.NewGuid(),
            CorrelationId = correlationId,
            SchemaVersion = ContractRules.SchemaVersion,
            OccurredAtUtc = occurredAtUtc ?? DateTimeOffset.UtcNow,
            MessageType = messageType,
            Payload = payload
        };
    }
}
