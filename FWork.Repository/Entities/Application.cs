namespace FWork.Repository.Entities;

public class Application
{
    public Guid ApplicationId { get; set; }
    public Guid JobId { get; set; }
    public Guid CandidateAccountId { get; set; }
    public Guid? CvId { get; set; }
    public string? CoverLetter { get; set; }
    public bool IsAiAllowed { get; set; }
    public string AiConsentVersion { get; set; } = string.Empty;
    public Enum.ApplicationStatus Status { get; set; }
    public string? InternalNote { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public DateTimeOffset StatusChangedAt { get; set; }

    public Job Job { get; set; } = null!;
    public Account CandidateAccount { get; set; } = null!;
    public Cv? Cv { get; set; }
    public ICollection<ApplicationStatusHistory> StatusHistory { get; set; } = [];
    public ICollection<Interview> Interviews { get; set; } = [];
    public Offer? Offer { get; set; }
    public ICollection<AiTask> AiTasks { get; set; } = [];
}
