namespace FWork.Repository.Entities;

public class Job
{
    public Guid JobId { get; set; }
    public Guid CompanyId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string[] Skills { get; set; } = [];
    public string? WorkSchedule { get; set; }
    public Enum.EmploymentType? EmploymentType { get; set; }
    public Enum.WorkMode? WorkMode { get; set; }
    public string? Location { get; set; }
    public bool IsSalaryNegotiable { get; set; }
    public long? SalaryMin { get; set; }
    public long? SalaryMax { get; set; }
    public DateTimeOffset? Deadline { get; set; }
    public Enum.JobStatus Status { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public Guid? ReviewedByAccountId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? RejectReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Company Company { get; set; } = null!;
    public Account? ReviewedByAccount { get; set; }
    public ICollection<JobRequirement> Requirements { get; set; } = [];
    public ICollection<Application> Applications { get; set; } = [];
}

public class JobRequirement
{
    public Guid JobRequirementId { get; set; }
    public Guid JobId { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public short SortOrder { get; set; }

    public Job Job { get; set; } = null!;
}
