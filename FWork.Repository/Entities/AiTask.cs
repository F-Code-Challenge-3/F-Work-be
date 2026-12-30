namespace FWork.Repository.Entities;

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
