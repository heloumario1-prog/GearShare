namespace GearShare.Client.Models;

public sealed class CustomerNotification
{
    // Source RabbitMQ MessageId is also the primary key for deduplication.
    public Guid Id { get; set; }
    public string CustomerId { get; set; } = "";
    public Guid InquiryId { get; set; }
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }
}
