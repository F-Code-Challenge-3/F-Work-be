using FWork.Repository.Enum;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.ApplicationService;

public interface IApplicationService
{
    // Shared transition helper for InterviewService & internal actions (never called by AI - BR-031)
    Task<Notifications.PendingNotification> TransitionInTransactionAsync(
        Guid applicationId,
        Guid actorAccountId,
        RoleType actorRole,
        ApplicationStatus toStatus,
        string? reason,
        NotificationType notificationType,
        CancellationToken ct);

    Task<Response.CandidateApplicationDetail> GetCandidateDetailAsync(
        Guid candidateAccountId, Guid applicationId, CancellationToken ct);
    Task<Response.CandidateApplicationDetail> WithdrawAsync(
        Guid candidateAccountId, Guid applicationId, Request.WithdrawRequest request, CancellationToken ct);

    Task<Response.RecruiterApplicationDetail> GetRecruiterDetailAsync(
        Guid recruiterAccountId, Guid applicationId, CancellationToken ct);
    Task<Response.RecruiterApplicationDetail> StartScreeningAsync(
        Guid recruiterAccountId, Guid applicationId, CancellationToken ct);
    Task<Response.RecruiterApplicationDetail> UpdateInternalNoteAsync(
        Guid recruiterAccountId, Guid applicationId, Request.UpdateInternalNoteRequest request, CancellationToken ct);
    Task<Response.RecruiterApplicationDetail> RejectAsync(
        Guid recruiterAccountId, Guid applicationId, Request.RejectApplicationRequest request, CancellationToken ct);

    // Offers (UC-17)
    Task<Response.RecruiterApplicationDetail> SendOfferAsync(
        Guid recruiterAccountId, Guid applicationId, Request.SendOfferRequest request, CancellationToken ct);
    Task<Response.RecruiterApplicationDetail> WithdrawOfferAsync(
        Guid recruiterAccountId, Guid applicationId, Request.WithdrawOfferRequest request, CancellationToken ct);
    Task<Response.CandidateApplicationDetail> AcceptOfferAsync(
        Guid candidateAccountId, Guid applicationId, CancellationToken ct);
    Task<Response.CandidateApplicationDetail> DeclineOfferAsync(
        Guid candidateAccountId, Guid applicationId, Request.DeclineOfferRequest request, CancellationToken ct);

    // Background maintenance (BR-016, UC-17/ALT-3)
    Task<Response.MaintenanceResult> RunMaintenanceAsync(CancellationToken ct);
}
