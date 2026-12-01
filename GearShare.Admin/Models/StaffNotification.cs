namespace GearShare.Admin.Models;
public sealed class StaffNotification
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class StaffNotificationRead
{
    public Guid NotificationId { get; set; }
    public string UserId { get; set; } = "";
}
