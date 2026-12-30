using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Applications = FWork.Service.ApplicationService;
using Notifications = FWork.Service.NotificationService;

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

public sealed class Service(
    AppDbContext db,
    Applications.IApplicationService applicationService,
    Notifications.INotificationService notificationService,
    IValidator<Request.ScheduleInterviewRequest> scheduleValidator,
    IValidator<Request.FeedbackRequest> feedbackValidator,
    IValidator<Request.RequestRescheduleRequest> requestRescheduleValidator) : IInterviewService
{
    public async Task<Applications.Response.RecruiterApplicationDetail> ScheduleAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        Request.ScheduleInterviewRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(scheduleValidator, request, ct);

        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            var app = await db.LockApplicationAsync(applicationId, ct)
                ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

            if (app.Job.Company.OwnerAccountId != recruiterAccountId)
            {
                throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");
            }

            if (app.Status is not (ApplicationStatus.SCREENING or ApplicationStatus.ASSESSMENT or ApplicationStatus.INTERVIEW))
            {
                throw new ConflictException("Không thể hẹn lịch phỏng vấn ở trạng thái hiện tại.", "INVALID_STATUS");
            }

            var hasUpcomingInterview = app.Interviews.Any(i => i.Status != InterviewStatus.CANCELLED && i.StartsAt > now);
            if (hasUpcomingInterview)
            {
                throw new ConflictException("Hồ sơ đã có lịch phỏng vấn chưa diễn ra. Vui lòng đổi lịch hiện tại.", "INVALID_STATUS");
            }

            if (app.Status != ApplicationStatus.INTERVIEW)
            {
                var transitioned = await applicationService.TransitionInTransactionAsync(
                    applicationId,
                    recruiterAccountId,
                    RoleType.RECRUITER,
                    ApplicationStatus.INTERVIEW,
                    null,
                    NotificationType.INTERVIEW_SCHEDULED,
                    Guid.Empty,
                    RoleType.CANDIDATE,
                    now,
                    ct);
                pending = transitioned.Notification;
            }
            else
            {
                pending = notificationService.Stage(
                    app.CandidateAccountId,
                    RoleType.CANDIDATE,
                    NotificationType.INTERVIEW_SCHEDULED,
                    jobId: app.JobId,
                    jobTitle: app.Job.Title,
                    applicationId: app.ApplicationId,
                    createdAt: now);
            }

            db.Interviews.Add(new Interview
            {
                InterviewId = Guid.NewGuid(),
                ApplicationId = app.ApplicationId,
                StartsAt = request.StartsAt!.Value.ToUniversalTime(),
                Mode = request.Mode!.Value,
                Location = request.Location.Trim(),
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                Status = InterviewStatus.PENDING,
                RescheduleReason = null,
                Feedback = null
            });

            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await applicationService.GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Applications.Response.RecruiterApplicationDetail> RescheduleAsync(
        Guid recruiterAccountId,
        Guid interviewId,
        Request.ScheduleInterviewRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(scheduleValidator, request, ct);

        Guid applicationId;
        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            var ownerLookup = await db.Interviews
                .AsNoTracking()
                .Where(i =>
                    i.InterviewId == interviewId
                    && i.Application.Job.Company.OwnerAccountId == recruiterAccountId)
                .Select(i => new { i.ApplicationId })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");

            var lockedApp = await db.LockApplicationAsync(ownerLookup.ApplicationId, ct)
                ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

            var interview = lockedApp.Interviews.FirstOrDefault(i => i.InterviewId == interviewId)
                ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");

            if (lockedApp.Status != ApplicationStatus.INTERVIEW
                || interview.Status == InterviewStatus.CANCELLED
                || interview.StartsAt <= now)
            {
                throw new ConflictException("Không thể đổi lịch phỏng vấn này.", "INVALID_STATUS");
            }

            applicationId = interview.ApplicationId;
            interview.StartsAt = request.StartsAt!.Value.ToUniversalTime();
            interview.Mode = request.Mode!.Value;
            interview.Location = request.Location.Trim();
            interview.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
            interview.Status = InterviewStatus.PENDING;
            interview.RescheduleReason = null;

            pending = notificationService.Stage(
                lockedApp.CandidateAccountId,
                RoleType.CANDIDATE,
                NotificationType.INTERVIEW_RESCHEDULED,
                jobId: lockedApp.JobId,
                jobTitle: lockedApp.Job.Title,
                applicationId: interview.ApplicationId,
                createdAt: now);

            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await applicationService.GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Applications.Response.RecruiterApplicationDetail> UpdateFeedbackAsync(
        Guid recruiterAccountId,
        Guid interviewId,
        Request.FeedbackRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(feedbackValidator, request, ct);

        var interview = await db.Interviews
            .Include(i => i.Application).ThenInclude(a => a.Job).ThenInclude(j => j.Company)
            .FirstOrDefaultAsync(i =>
                i.InterviewId == interviewId
                && i.Application.Job.Company.OwnerAccountId == recruiterAccountId, ct)
            ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");

        interview.Feedback = string.IsNullOrWhiteSpace(request.Feedback) ? null : request.Feedback.Trim();
        await db.SaveChangesAsync(ct);

        return await applicationService.GetRecruiterDetailAsync(recruiterAccountId, interview.ApplicationId, ct);
    }

    public async Task<Applications.Response.CandidateApplicationDetail> ConfirmAsync(
        Guid candidateAccountId,
        Guid interviewId,
        CancellationToken ct)
    {
        Guid applicationId;
        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            var ownerLookup = await db.Interviews
                .AsNoTracking()
                .Where(i =>
                    i.InterviewId == interviewId
                    && i.Application.CandidateAccountId == candidateAccountId)
                .Select(i => new { i.ApplicationId })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");

            var lockedApp = await db.LockApplicationAsync(ownerLookup.ApplicationId, ct)
                ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

            var interview = lockedApp.Interviews.FirstOrDefault(i => i.InterviewId == interviewId)
                ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");

            if (lockedApp.Status != ApplicationStatus.INTERVIEW
                || interview.Status != InterviewStatus.PENDING
                || interview.StartsAt <= now)
            {
                throw new ConflictException("Chỉ xác nhận được lịch phỏng vấn chưa diễn ra đang chờ xác nhận.", "INVALID_STATUS");
            }

            applicationId = interview.ApplicationId;
            interview.Status = InterviewStatus.CONFIRMED;

            pending = notificationService.Stage(
                lockedApp.Job.Company.OwnerAccountId,
                RoleType.RECRUITER,
                NotificationType.INTERVIEW_CONFIRMED,
                jobId: lockedApp.JobId,
                jobTitle: lockedApp.Job.Title,
                applicationId: interview.ApplicationId,
                createdAt: now);

            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await applicationService.GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }

    public async Task<Applications.Response.CandidateApplicationDetail> RequestRescheduleAsync(
        Guid candidateAccountId,
        Guid interviewId,
        Request.RequestRescheduleRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(requestRescheduleValidator, request, ct);

        Guid applicationId;
        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            var ownerLookup = await db.Interviews
                .AsNoTracking()
                .Where(i =>
                    i.InterviewId == interviewId
                    && i.Application.CandidateAccountId == candidateAccountId)
                .Select(i => new { i.ApplicationId })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");

            var lockedApp = await db.LockApplicationAsync(ownerLookup.ApplicationId, ct)
                ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

            var interview = lockedApp.Interviews.FirstOrDefault(i => i.InterviewId == interviewId)
                ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");

            if (lockedApp.Status != ApplicationStatus.INTERVIEW
                || interview.Status is not (InterviewStatus.PENDING or InterviewStatus.CONFIRMED)
                || interview.StartsAt <= now)
            {
                throw new ConflictException("Không thể xin đổi lịch phỏng vấn ở trạng thái hiện tại.", "INVALID_STATUS");
            }

            applicationId = interview.ApplicationId;
            interview.Status = InterviewStatus.RESCHEDULE_REQUESTED;
            interview.RescheduleReason = request.Reason.Trim();

            pending = notificationService.Stage(
                lockedApp.Job.Company.OwnerAccountId,
                RoleType.RECRUITER,
                NotificationType.INTERVIEW_RESCHEDULE_REQUESTED,
                jobId: lockedApp.JobId,
                jobTitle: lockedApp.Job.Title,
                applicationId: interview.ApplicationId,
                createdAt: now);

            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await applicationService.GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }
}
