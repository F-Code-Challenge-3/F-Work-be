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
