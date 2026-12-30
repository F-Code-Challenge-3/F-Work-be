using FWork.Repository.Enum;

namespace FWork.Service.JobService;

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
