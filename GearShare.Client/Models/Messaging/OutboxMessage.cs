
namespace GearShare.Client.Models.Messaging;

public class OutboxMessage
{
    public Guid MessageId { get; set; }

    public Guid CorrelationId { get; set; }

    public int SchemaVersion { get; set; } = 1;

    public string MessageType { get; set; } = string.Empty;

    public string Exchange { get; set; } = string.Empty;

    public string RoutingKey { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = string.Empty;

    public DateTime OccurredAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? PublishedAtUtc { get; set; }

    public int AttemptCount { get; set; }

    public DateTime? NextAttemptAtUtc { get; set; }

    public string? LastError { get; set; }
}
