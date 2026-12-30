using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.ApplicationService;

public sealed partial class Service(
    AppDbContext db,
    Notifications.INotificationService notificationService,
    IValidator<Request.WithdrawRequest> withdrawValidator,
    IValidator<Request.RejectApplicationRequest> rejectValidator,
    IValidator<Request.UpdateInternalNoteRequest> noteValidator,
    IValidator<Request.SendOfferRequest> sendOfferValidator,
    IValidator<Request.WithdrawOfferRequest> withdrawOfferValidator,
    IValidator<Request.DeclineOfferRequest> declineOfferValidator) : IApplicationService
{
    public async Task<Notifications.PendingNotification> TransitionInTransactionAsync(
        Guid applicationId,
        Guid actorAccountId,
        RoleType actorRole,
        ApplicationStatus toStatus,
        string? reason,
        NotificationType notificationType,
        CancellationToken ct)
    {
        var application = await db.LockApplicationAsync(applicationId, ct)
            ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

        // Lấy giờ sau khi giữ được khóa, nếu không thao tác phải chờ sẽ mang giờ cũ và đứng sai chỗ trong lịch sử.
        var now = DateTimeOffset.UtcNow;

        var isAuthorized = actorRole == RoleType.CANDIDATE
            ? application.CandidateAccountId == actorAccountId
            : application.Job.Company.OwnerAccountId == actorAccountId;

        if (!isAuthorized)
        {
            throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");
        }

        if (!ApplicationStateMachine.CanTransition(application.Status, toStatus, actorRole))
        {
            throw new ConflictException("Trạng thái hồ sơ đã thay đổi hoặc không hợp lệ.", "INVALID_STATUS");
        }

        var fromStatus = application.Status;
        application.Status = toStatus;
        application.StatusChangedAt = now;

        // Cancel upcoming interviews whenever leaving INTERVIEW
        if (fromStatus == ApplicationStatus.INTERVIEW && toStatus != ApplicationStatus.INTERVIEW)
        {
            foreach (var interview in application.Interviews
                         .Where(i => i.Status != InterviewStatus.CANCELLED && i.StartsAt > now))
            {
                interview.Status = InterviewStatus.CANCELLED;
            }
        }

        db.ApplicationStatusHistories.Add(new ApplicationStatusHistory
        {
            ApplicationId = application.ApplicationId,
            FromStatus = fromStatus,
            ToStatus = toStatus,
            ChangedByAccountId = actorAccountId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            ChangedAt = now
        });

        return notificationService.StageForApplication(
            application,
            actorRole == RoleType.CANDIDATE ? RoleType.RECRUITER : RoleType.CANDIDATE,
            notificationType,
            now);
    }

    public async Task<Response.CandidateApplicationDetail> WithdrawAsync(
        Guid candidateAccountId,
        Guid applicationId,
        Request.WithdrawRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(withdrawValidator, request, ct);
        await ChangeStatusAsync(
            applicationId, candidateAccountId, RoleType.CANDIDATE,
            ApplicationStatus.WITHDRAWN, request.Reason, NotificationType.APPLICATION_WITHDRAWN, ct);
        return await GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> StartScreeningAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        await ChangeStatusAsync(
            applicationId, recruiterAccountId, RoleType.RECRUITER,
            ApplicationStatus.SCREENING, null, NotificationType.APPLICATION_SCREENING, ct);
        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> UpdateInternalNoteAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        Request.UpdateInternalNoteRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(noteValidator, request, ct);

        var application = await db.Applications
            .FirstOrDefaultAsync(a =>
                a.ApplicationId == applicationId
                && a.Job.Company.OwnerAccountId == recruiterAccountId, ct)
            ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

        application.InternalNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        await db.SaveChangesAsync(ct);

        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> RejectAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        Request.RejectApplicationRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(rejectValidator, request, ct);
        await ChangeStatusAsync(
            applicationId, recruiterAccountId, RoleType.RECRUITER,
            ApplicationStatus.REJECTED, request.Reason, NotificationType.APPLICATION_REJECTED, ct);
        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> SendOfferAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        Request.SendOfferRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(sendOfferValidator, request, ct);
        await ChangeStatusAsync(
            applicationId, recruiterAccountId, RoleType.RECRUITER,
            ApplicationStatus.OFFERED, null, NotificationType.OFFER_SENT, ct,
            new Offer
            {
                ApplicationId = applicationId,
                Salary = request.Salary!.Value,
                StartDate = request.StartDate!.Value,
                RespondBy = request.RespondBy!.Value.ToUniversalTime(),
                Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim()
            });
        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> WithdrawOfferAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        Request.WithdrawOfferRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(withdrawOfferValidator, request, ct);
        await ChangeStatusAsync(
            applicationId, recruiterAccountId, RoleType.RECRUITER,
            ApplicationStatus.NO_AGREEMENT, request.Reason, NotificationType.OFFER_WITHDRAWN, ct);
        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.CandidateApplicationDetail> AcceptOfferAsync(
        Guid candidateAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        await ChangeStatusAsync(
            applicationId, candidateAccountId, RoleType.CANDIDATE,
            ApplicationStatus.HIRED, null, NotificationType.OFFER_ACCEPTED, ct);
        return await GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }

    public async Task<Response.CandidateApplicationDetail> DeclineOfferAsync(
        Guid candidateAccountId,
        Guid applicationId,
        Request.DeclineOfferRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(declineOfferValidator, request, ct);
        await ChangeStatusAsync(
            applicationId, candidateAccountId, RoleType.CANDIDATE,
            ApplicationStatus.NO_AGREEMENT, request.Reason, NotificationType.OFFER_DECLINED, ct);
        return await GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }

    public async Task<Response.MaintenanceResult> RunMaintenanceAsync(CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var now = DateTimeOffset.UtcNow;

        // 1. Close expired PUBLISHED or HIDDEN jobs (BR-016)
        var expiredJobs = await db.Jobs
            .Where(j => (j.Status == JobStatus.PUBLISHED || j.Status == JobStatus.HIDDEN)
                && j.Deadline != null
                && j.Deadline <= now)
            .ToListAsync(ct);

        foreach (var job in expiredJobs)
        {
            job.Status = JobStatus.CLOSED;
        }

        // 2. Notify both parties ONCE for overdue OFFERED applications without changing status (UC-17/ALT-3)
        var overdueQuery = db.Offers
            .Where(o => o.OverdueNotifiedAt == null
                && o.RespondBy <= now
                && o.Application.Status == ApplicationStatus.OFFERED);

        // Đọc sau khi khóa, nên bỏ qua hồ sơ mà worker khác vừa báo hoặc hai bên vừa trả lời.
        await db.LockRowsAsync(overdueQuery.Select(o => o.Application), a => a.ApplicationId, ct);
        var overdueOffers = await overdueQuery
            .Include(o => o.Application).ThenInclude(a => a.Job).ThenInclude(j => j.Company)
            .ToListAsync(ct);
        var pending = new List<Notifications.PendingNotification>();
        foreach (var offer in overdueOffers)
        {
            offer.OverdueNotifiedAt = now;
            pending.Add(notificationService.StageForApplication(
                offer.Application, RoleType.CANDIDATE, NotificationType.OFFER_OVERDUE, now));
            pending.Add(notificationService.StageForApplication(
                offer.Application, RoleType.RECRUITER, NotificationType.OFFER_OVERDUE, now));
        }

        await db.SaveAndCommitAsync(tx, ct);
        await notificationService.TryPushManyAsync(pending, ct);
        return new Response.MaintenanceResult(expiredJobs.Count, overdueOffers.Count);
    }

    private async Task ChangeStatusAsync(
        Guid applicationId,
        Guid actorAccountId,
        RoleType actorRole,
        ApplicationStatus toStatus,
        string? reason,
        NotificationType notificationType,
        CancellationToken ct,
        Offer? newOffer = null)
    {
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var pending = await TransitionInTransactionAsync(
            applicationId, actorAccountId, actorRole, toStatus, reason, notificationType, ct);
        if (newOffer is not null)
        {
            db.Offers.Add(newOffer);
        }

        await db.SaveAndCommitAsync(tx, ct);
        await notificationService.TryPushAsync(pending, ct);
    }
}
