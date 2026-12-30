using System.Text.Json;
using FWork.Repository.Enum;

namespace FWork.Service.ApplicationService;

public static class Response
{
    public sealed class CvSummaryDto
    {
        public string Name { get; init; } = string.Empty;
        public bool HasText { get; init; }
    }

    public sealed class StatusHistoryDto
    {
        public ApplicationStatus Status { get; init; }
        public string ChangedBy { get; init; } = string.Empty;
        public string? Reason { get; init; }
        public DateTimeOffset ChangedAt { get; init; }
    }

    public sealed class CandidateInterviewDto
    {
        public Guid InterviewId { get; init; }
        public DateTimeOffset StartsAt { get; init; }
        public InterviewMode Mode { get; init; }
        public string Location { get; init; } = string.Empty;
        public string? Note { get; init; }
        public InterviewStatus Status { get; init; }
        public string? RescheduleReason { get; init; }
    }

    public sealed class RecruiterInterviewDto
    {
        public Guid InterviewId { get; init; }
        public DateTimeOffset StartsAt { get; init; }
        public InterviewMode Mode { get; init; }
        public string Location { get; init; } = string.Empty;
        public string? Note { get; init; }
        public InterviewStatus Status { get; init; }
        public string? RescheduleReason { get; init; }
        public string? Feedback { get; init; }
    }

    public sealed class OfferDto
    {
        public long Salary { get; init; }
        public DateOnly StartDate { get; init; }
        public DateTimeOffset RespondBy { get; init; }
        public string? Message { get; init; }
    }

    public sealed class AiAnalysisDto
    {
        public string Status { get; init; } = string.Empty;
        public JsonElement? Result { get; init; }
    }

    public sealed class CandidateApplicationDetail
    {
        public Guid ApplicationId { get; init; }
        public Guid JobId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public string CompanyName { get; init; } = string.Empty;
        public ApplicationStatus Status { get; init; }
        public DateTimeOffset SubmittedAt { get; init; }
        public CvSummaryDto? Cv { get; init; }
        public string? CoverLetter { get; init; }
        public bool IsAiAllowed { get; init; }
        public IReadOnlyList<StatusHistoryDto> History { get; init; } = [];
        public IReadOnlyList<CandidateInterviewDto> Interviews { get; init; } = [];
        public OfferDto? Offer { get; init; }
    }

    public sealed class RecruiterApplicationDetail
    {
        public Guid ApplicationId { get; init; }
        public Guid JobId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public string CandidateName { get; init; } = string.Empty;
        public ApplicationStatus Status { get; init; }
        public DateTimeOffset SubmittedAt { get; init; }
        public CvSummaryDto? Cv { get; init; }
        public string? CoverLetter { get; init; }
        public string? InternalNote { get; init; }
        public IReadOnlyList<StatusHistoryDto> History { get; init; } = [];
        public IReadOnlyList<RecruiterInterviewDto> Interviews { get; init; } = [];
        public OfferDto? Offer { get; init; }
        public AiAnalysisDto? AiAnalysis { get; init; }
    }

    public sealed record MaintenanceResult(int ClosedJobsCount, int OverdueOffersNotifiedCount);
}
