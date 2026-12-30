namespace FWork.Repository.Entities;

public class Cv
{
    public Guid CvId { get; set; }
    public Guid AccountId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public int FileSize { get; set; }
    public string? TextContent { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public Account Account { get; set; } = null!;
    public ICollection<Application> Applications { get; set; } = [];
}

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

public class ApplicationStatusHistory
{
    public Guid ApplicationId { get; set; }
    public Enum.ApplicationStatus ToStatus { get; set; }
    public Enum.ApplicationStatus? FromStatus { get; set; }
    public Guid ChangedByAccountId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset ChangedAt { get; set; }

    public Application Application { get; set; } = null!;
    public Account ChangedByAccount { get; set; } = null!;
}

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

public class Offer
{
    public Guid ApplicationId { get; set; }
    public long Salary { get; set; }
    public DateOnly StartDate { get; set; }
    public DateTimeOffset RespondBy { get; set; }
    public string? Message { get; set; }
    public DateTimeOffset? OverdueNotifiedAt { get; set; }

    public Application Application { get; set; } = null!;
}
