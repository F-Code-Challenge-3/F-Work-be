namespace FWork.Repository.Entities;

public class Interview
{
    public Guid InterviewId { get; set; }
    public Guid ApplicationId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public Enum.InterviewMode Mode { get; set; }
    public string Location { get; set; } = string.Empty;
    public string? Note { get; set; }
    public Enum.InterviewStatus Status { get; set; }
    public string? RescheduleReason { get; set; }
    public string? Feedback { get; set; }

    public Application Application { get; set; } = null!;
}
