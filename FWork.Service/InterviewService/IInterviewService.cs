using Applications = FWork.Service.ApplicationService;

namespace FWork.Service.InterviewService;

public interface IInterviewService
{
    Task<Applications.Response.RecruiterApplicationDetail> ScheduleAsync(
        Guid recruiterAccountId, Guid applicationId, Request.ScheduleInterviewRequest request, CancellationToken ct);
    Task<Applications.Response.RecruiterApplicationDetail> RescheduleAsync(
        Guid recruiterAccountId, Guid interviewId, Request.ScheduleInterviewRequest request, CancellationToken ct);
    Task<Applications.Response.RecruiterApplicationDetail> UpdateFeedbackAsync(
        Guid recruiterAccountId, Guid interviewId, Request.FeedbackRequest request, CancellationToken ct);
    Task<Applications.Response.CandidateApplicationDetail> ConfirmAsync(
        Guid candidateAccountId, Guid interviewId, CancellationToken ct);
    Task<Applications.Response.CandidateApplicationDetail> RequestRescheduleAsync(
        Guid candidateAccountId, Guid interviewId, Request.RequestRescheduleRequest request, CancellationToken ct);
}
