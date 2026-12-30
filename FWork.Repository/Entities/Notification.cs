namespace FWork.Repository.Entities;

public class Notification
{
    public Guid NotificationId { get; set; }
    public Guid AccountId { get; set; }
    public Enum.RoleType Role { get; set; }
    public Enum.NotificationType Type { get; set; }
    public Guid? JobId { get; set; }
    public Guid? ApplicationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }

    public Account Account { get; set; } = null!;
    public Job? Job { get; set; }
    public Application? Application { get; set; }
}
