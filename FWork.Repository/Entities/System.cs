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

public class AiTask
{
    public Guid AiTaskId { get; set; }
    public Enum.AiTaskType Type { get; set; }
    public Guid? ApplicationId { get; set; }
    public Enum.AiTaskStatus Status { get; set; }
    public short AttemptCount { get; set; }
    public DateTimeOffset RunAfter { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public string? ErrorCode { get; set; }
    public string? Result { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Application? Application { get; set; }
}

public class AccessLog
{
    public Guid AccessLogId { get; set; }
    public Guid AccountId { get; set; }
    public Enum.AccessLogResourceType ResourceType { get; set; }
    public Guid ResourceId { get; set; }
    public DateTimeOffset AccessedAt { get; set; }

    public Account Account { get; set; } = null!;
}
