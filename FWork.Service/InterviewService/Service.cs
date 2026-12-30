using System.Linq.Expressions;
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

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var app = await db.LockApplicationAsync(applicationId, ct);
        if (app is null || app.Job.Company.OwnerAccountId != recruiterAccountId)
        {
            throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");
        }

        if (app.Status is not (ApplicationStatus.SCREENING or ApplicationStatus.ASSESSMENT or ApplicationStatus.INTERVIEW))
        {
            throw new ConflictException("Không thể hẹn lịch phỏng vấn ở trạng thái hiện tại.", "INVALID_STATUS");
        }

        var now = DateTimeOffset.UtcNow;
        if (app.Interviews.Any(i => i.Status != InterviewStatus.CANCELLED && i.StartsAt > now))
        {
            throw new ConflictException("Hồ sơ đã có lịch phỏng vấn chưa diễn ra. Vui lòng đổi lịch hiện tại.", "INVALID_STATUS");
        }

        var pending = app.Status == ApplicationStatus.INTERVIEW
            ? notificationService.StageForApplication(app, RoleType.CANDIDATE, NotificationType.INTERVIEW_SCHEDULED, now)
            : await applicationService.TransitionInTransactionAsync(
                applicationId, recruiterAccountId, RoleType.RECRUITER,
                ApplicationStatus.INTERVIEW, null, NotificationType.INTERVIEW_SCHEDULED, ct);

        var interview = new Interview { InterviewId = Guid.NewGuid(), ApplicationId = applicationId };
        ApplySchedule(interview, request);
        db.Interviews.Add(interview);

        await db.SaveAndCommitAsync(tx, ct);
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

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var interview = await LockInterviewAsync(
            interviewId, i => i.Application.Job.Company.OwnerAccountId == recruiterAccountId, ct);
        var now = DateTimeOffset.UtcNow;
        if (interview.Application.Status != ApplicationStatus.INTERVIEW
            || interview.Status == InterviewStatus.CANCELLED
            || interview.StartsAt <= now)
        {
            throw new ConflictException("Không thể đổi lịch phỏng vấn này.", "INVALID_STATUS");
        }

        ApplySchedule(interview, request);
        var pending = notificationService.StageForApplication(
            interview.Application, RoleType.CANDIDATE, NotificationType.INTERVIEW_RESCHEDULED, now);

        await db.SaveAndCommitAsync(tx, ct);
        await notificationService.TryPushAsync(pending, ct);
        return await applicationService.GetRecruiterDetailAsync(recruiterAccountId, interview.ApplicationId, ct);
    }

    public async Task<Applications.Response.RecruiterApplicationDetail> UpdateFeedbackAsync(
        Guid recruiterAccountId,
        Guid interviewId,
        Request.FeedbackRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(feedbackValidator, request, ct);

        var interview = await db.Interviews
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
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var interview = await LockInterviewAsync(
            interviewId, i => i.Application.CandidateAccountId == candidateAccountId, ct);
        var now = DateTimeOffset.UtcNow;
        if (interview.Application.Status != ApplicationStatus.INTERVIEW
            || interview.Status != InterviewStatus.PENDING
            || interview.StartsAt <= now)
        {
            throw new ConflictException("Chỉ xác nhận được lịch phỏng vấn chưa diễn ra đang chờ xác nhận.", "INVALID_STATUS");
        }

        interview.Status = InterviewStatus.CONFIRMED;
        var pending = notificationService.StageForApplication(
            interview.Application, RoleType.RECRUITER, NotificationType.INTERVIEW_CONFIRMED, now);

        await db.SaveAndCommitAsync(tx, ct);
        await notificationService.TryPushAsync(pending, ct);
        return await applicationService.GetCandidateDetailAsync(candidateAccountId, interview.ApplicationId, ct);
    }

    public async Task<Applications.Response.CandidateApplicationDetail> RequestRescheduleAsync(
        Guid candidateAccountId,
        Guid interviewId,
        Request.RequestRescheduleRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(requestRescheduleValidator, request, ct);

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var interview = await LockInterviewAsync(
            interviewId, i => i.Application.CandidateAccountId == candidateAccountId, ct);
        var now = DateTimeOffset.UtcNow;
        if (interview.Application.Status != ApplicationStatus.INTERVIEW
            || interview.Status is not (InterviewStatus.PENDING or InterviewStatus.CONFIRMED)
            || interview.StartsAt <= now)
        {
            throw new ConflictException("Không thể xin đổi lịch phỏng vấn ở trạng thái hiện tại.", "INVALID_STATUS");
        }

        interview.Status = InterviewStatus.RESCHEDULE_REQUESTED;
        interview.RescheduleReason = request.Reason.Trim();
        var pending = notificationService.StageForApplication(
            interview.Application, RoleType.RECRUITER, NotificationType.INTERVIEW_RESCHEDULE_REQUESTED, now);

        await db.SaveAndCommitAsync(tx, ct);
        await notificationService.TryPushAsync(pending, ct);
        return await applicationService.GetCandidateDetailAsync(candidateAccountId, interview.ApplicationId, ct);
    }

    /// <summary>Khóa dòng hồ sơ chứa lịch này. Lịch của người khác cũng báo không tìm thấy.</summary>
    private async Task<Interview> LockInterviewAsync(
        Guid interviewId,
        Expression<Func<Interview, bool>> belongsToCaller,
        CancellationToken ct)
    {
        var applicationId = await db.Interviews
            .Where(i => i.InterviewId == interviewId)
            .Where(belongsToCaller)
            .Select(i => (Guid?)i.ApplicationId)
            .FirstOrDefaultAsync(ct);
        var application = applicationId is null ? null : await db.LockApplicationAsync(applicationId.Value, ct);

        return application?.Interviews.FirstOrDefault(i => i.InterviewId == interviewId)
            ?? throw new NotFoundException("Interview not found.", "INTERVIEW_NOT_FOUND");
    }

    private static void ApplySchedule(Interview interview, Request.ScheduleInterviewRequest request)
    {
        interview.StartsAt = request.StartsAt!.Value.ToUniversalTime();
        interview.Mode = request.Mode!.Value;
        interview.Location = request.Location.Trim();
        interview.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        interview.Status = InterviewStatus.PENDING;
        interview.RescheduleReason = null;
    }
}
