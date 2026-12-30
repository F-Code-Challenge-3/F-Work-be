using FWork.Repository.Enum;

namespace FWork.Service.JobService;

public static class Request
{
    public sealed class JobRequirementInput
    {
        public string Content { get; set; } = string.Empty;
        public bool IsRequired { get; set; }
    }

    public sealed class UpsertJobRequest
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public List<string>? Skills { get; set; }
        public List<JobRequirementInput>? Requirements { get; set; }
        public string? WorkSchedule { get; set; }
        public EmploymentType? EmploymentType { get; set; }
        public WorkMode? WorkMode { get; set; }
        public string? Location { get; set; }
        public bool IsSalaryNegotiable { get; set; }
        public long? SalaryMin { get; set; }
        public long? SalaryMax { get; set; }
        public DateTimeOffset? Deadline { get; set; }
    }

    public sealed class PublicJobQuery
    {
        public string? Keyword { get; set; }
        public string? Skill { get; set; }
        public string? Location { get; set; }
        public EmploymentType? EmploymentType { get; set; }
        public WorkMode? WorkMode { get; set; }
        public long? MinSalary { get; set; }
        public int Page { get; set; } = 1;
    }

    public sealed class RejectJobRequest
    {
        public string Reason { get; set; } = string.Empty;
    }
}

public static class Response
{
    public sealed class JobRequirementDto
    {
        public Guid JobRequirementId { get; init; }
        public string Content { get; init; } = string.Empty;
        public bool IsRequired { get; init; }
    }

    public sealed class CompanyInfoDto
    {
        public string Name { get; init; } = string.Empty;
        public string Address { get; init; } = string.Empty;
        public string? Website { get; init; }
        public string? Description { get; init; }
    }

    public class PublicJobDetail
    {
        public Guid JobId { get; init; }
        public string Title { get; init; } = string.Empty;
        public string? Description { get; init; }
        public IReadOnlyList<string> Skills { get; init; } = [];
        public IReadOnlyList<JobRequirementDto> Requirements { get; init; } = [];
        public string? WorkSchedule { get; init; }
        public EmploymentType? EmploymentType { get; init; }
        public WorkMode? WorkMode { get; init; }
        public string? Location { get; init; }
        public bool IsSalaryNegotiable { get; init; }
        public long? SalaryMin { get; init; }
        public long? SalaryMax { get; init; }
        public DateTimeOffset? Deadline { get; init; }
        public CompanyInfoDto Company { get; init; } = null!;
    }

    public sealed class ManagedJobDetail : PublicJobDetail
    {
        public JobStatus Status { get; init; }
        public string? RejectReason { get; init; }
        public DateTimeOffset? SubmittedAt { get; init; }
    }

    public sealed class PublicJobSummary
    {
        public Guid JobId { get; init; }
        public string Title { get; init; } = string.Empty;
        public string CompanyName { get; init; } = string.Empty;
        public IReadOnlyList<string> Skills { get; init; } = [];
        public EmploymentType? EmploymentType { get; init; }
        public WorkMode? WorkMode { get; init; }
        public string? Location { get; init; }
        public long? SalaryMin { get; init; }
        public long? SalaryMax { get; init; }
        public DateTimeOffset? Deadline { get; init; }
    }

    public sealed class RecruiterJobSummary
    {
        public Guid JobId { get; init; }
        public string Title { get; init; } = string.Empty;
        public JobStatus Status { get; init; }
        public DateTimeOffset? Deadline { get; init; }
        public int ApplicationCount { get; init; }
    }

    public sealed class AdminJobSummary
    {
        public Guid JobId { get; init; }
        public string Title { get; init; } = string.Empty;
        public string CompanyName { get; init; } = string.Empty;
        public JobStatus Status { get; init; }
        public DateTimeOffset? Deadline { get; init; }
        public DateTimeOffset? SubmittedAt { get; init; }
    }
}
