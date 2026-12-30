using FWork.Repository.Enum;

namespace FWork.Service.InterviewService;

public static class Request
{
    public sealed class ScheduleInterviewRequest
    {
        public DateTimeOffset? StartsAt { get; set; }
        public InterviewMode? Mode { get; set; }
        public string Location { get; set; } = string.Empty;
        public string? Note { get; set; }
    }

    public sealed class FeedbackRequest
    {
        public string? Feedback { get; set; }
    }

    public sealed class RequestRescheduleRequest
    {
        public string Reason { get; set; } = string.Empty;
    }
}
