
namespace GearShare.Client.Models.Messaging;

public class InboxMessage
{
    public Guid MessageId { get; set; }

    public Guid CorrelationId { get; set; }

    public string MessageType { get; set; } = string.Empty;

    public DateTime ProcessedAtUtc { get; set; }
}
