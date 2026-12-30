using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using FileStorage = FWork.Service.FileStorageService;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.ApplicationService;

public sealed partial class Service(
    AppDbContext db,
    Notifications.INotificationService notificationService,
    FileStorage.IFileStorageService fileStorageService,
    IValidator<Request.WithdrawRequest> withdrawValidator,
    IValidator<Request.RejectApplicationRequest> rejectValidator,
    IValidator<Request.UpdateInternalNoteRequest> noteValidator,
    IValidator<Request.SendOfferRequest> sendOfferValidator,
    IValidator<Request.WithdrawOfferRequest> withdrawOfferValidator,
    IValidator<Request.DeclineOfferRequest> declineOfferValidator) : IApplicationService
{
    private const int DefaultPageSize = 10;

    public async Task<(Application Application, Notifications.PendingNotification Notification)> TransitionInTransactionAsync(
        Guid applicationId,
        Guid actorAccountId,
        RoleType actorRole,
        ApplicationStatus toStatus,
        string? reason,
        NotificationType notificationType,
        Guid notifyAccountId,
        RoleType notifyRole,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var application = await db.LockApplicationAsync(applicationId, ct)
            ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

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

        var recipientId = notifyAccountId != Guid.Empty
            ? notifyAccountId
            : actorRole == RoleType.CANDIDATE
                ? application.Job.Company.OwnerAccountId
                : application.CandidateAccountId;

        var pending = notificationService.Stage(
            recipientId,
            notifyRole,
            notificationType,
            jobId: application.JobId,
            jobTitle: application.Job.Title,
            applicationId: application.ApplicationId,
            createdAt: now);

        return (application, pending);
    }

    public async Task<Response.CandidateApplicationDetail> WithdrawAsync(
        Guid candidateAccountId,
        Guid applicationId,
        Request.WithdrawRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(withdrawValidator, request, ct);

        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var result = await TransitionInTransactionAsync(
                applicationId,
                candidateAccountId,
                RoleType.CANDIDATE,
                ApplicationStatus.WITHDRAWN,
                request.Reason,
                NotificationType.APPLICATION_WITHDRAWN,
                Guid.Empty,
                RoleType.RECRUITER,
                DateTimeOffset.UtcNow,
                ct);

            pending = result.Notification;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> StartScreeningAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var result = await TransitionInTransactionAsync(
                applicationId,
                recruiterAccountId,
                RoleType.RECRUITER,
                ApplicationStatus.SCREENING,
                null,
                NotificationType.APPLICATION_SCREENING,
                Guid.Empty,
                RoleType.CANDIDATE,
                DateTimeOffset.UtcNow,
                ct);

            pending = result.Notification;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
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
            .Include(a => a.Job).ThenInclude(j => j.Company)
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

        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var result = await TransitionInTransactionAsync(
                applicationId,
                recruiterAccountId,
                RoleType.RECRUITER,
                ApplicationStatus.REJECTED,
                request.Reason,
                NotificationType.APPLICATION_REJECTED,
                Guid.Empty,
                RoleType.CANDIDATE,
                DateTimeOffset.UtcNow,
                ct);

            pending = result.Notification;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> SendOfferAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        Request.SendOfferRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(sendOfferValidator, request, ct);

        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            var result = await TransitionInTransactionAsync(
                applicationId,
                recruiterAccountId,
                RoleType.RECRUITER,
                ApplicationStatus.OFFERED,
                null,
                NotificationType.OFFER_SENT,
                Guid.Empty,
                RoleType.CANDIDATE,
                now,
                ct);

            db.Offers.Add(new Offer
            {
                ApplicationId = result.Application.ApplicationId,
                Salary = request.Salary!.Value,
                StartDate = request.StartDate!.Value,
                RespondBy = request.RespondBy!.Value.ToUniversalTime(),
                Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim(),
                OverdueNotifiedAt = null
            });

            pending = result.Notification;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> WithdrawOfferAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        Request.WithdrawOfferRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(withdrawOfferValidator, request, ct);

        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var result = await TransitionInTransactionAsync(
                applicationId,
                recruiterAccountId,
                RoleType.RECRUITER,
                ApplicationStatus.NO_AGREEMENT,
                request.Reason,
                NotificationType.OFFER_WITHDRAWN,
                Guid.Empty,
                RoleType.CANDIDATE,
                DateTimeOffset.UtcNow,
                ct);

            pending = result.Notification;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await GetRecruiterDetailAsync(recruiterAccountId, applicationId, ct);
    }

    public async Task<Response.CandidateApplicationDetail> AcceptOfferAsync(
        Guid candidateAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var result = await TransitionInTransactionAsync(
                applicationId,
                candidateAccountId,
                RoleType.CANDIDATE,
                ApplicationStatus.HIRED,
                null,
                NotificationType.OFFER_ACCEPTED,
                Guid.Empty,
                RoleType.RECRUITER,
                DateTimeOffset.UtcNow,
                ct);

            pending = result.Notification;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }

    public async Task<Response.CandidateApplicationDetail> DeclineOfferAsync(
        Guid candidateAccountId,
        Guid applicationId,
        Request.DeclineOfferRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(declineOfferValidator, request, ct);

        Notifications.PendingNotification pending;
        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var result = await TransitionInTransactionAsync(
                applicationId,
                candidateAccountId,
                RoleType.CANDIDATE,
                ApplicationStatus.NO_AGREEMENT,
                request.Reason,
                NotificationType.OFFER_DECLINED,
                Guid.Empty,
                RoleType.RECRUITER,
                DateTimeOffset.UtcNow,
                ct);

            pending = result.Notification;
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushAsync(pending, ct);
        return await GetCandidateDetailAsync(candidateAccountId, applicationId, ct);
    }

    public async Task<Response.MaintenanceResult> RunMaintenanceAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var pendingNotifications = new List<Notifications.PendingNotification>();
        var closedJobsCount = 0;
        var overdueOffersCount = 0;

        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            // 1. Close expired PUBLISHED or HIDDEN jobs (BR-016)
            var expiredJobs = await db.Jobs
                .Where(j => (j.Status == JobStatus.PUBLISHED || j.Status == JobStatus.HIDDEN)
                    && j.Deadline != null
                    && j.Deadline <= now)
                .ToListAsync(ct);

            foreach (var job in expiredJobs)
            {
                job.Status = JobStatus.CLOSED;
                closedJobsCount++;
            }

            // 2. Notify both parties ONCE for overdue OFFERED applications without changing status (UC-17/ALT-3)
            List<Offer> overdueOffers;
            if (db.Database.IsNpgsql())
            {
                var lockedIds = await db.Database
                    .SqlQuery<Guid>($"""
                        SELECT o.application_id AS "Value"
                        FROM "Offer" o
                        INNER JOIN "Application" a ON a.application_id = o.application_id
                        WHERE o.overdue_notified_at IS NULL
                          AND o.respond_by <= {now}
                          AND a.status = 'OFFERED'
                        FOR UPDATE OF o SKIP LOCKED
                        """)
                    .ToListAsync(ct);

                overdueOffers = lockedIds.Count == 0
                    ? []
                    : await db.Offers
                        .Include(o => o.Application).ThenInclude(a => a.Job).ThenInclude(j => j.Company)
                        .Where(o => lockedIds.Contains(o.ApplicationId))
                        .ToListAsync(ct);
            }
            else
            {
                overdueOffers = await db.Offers
                    .Include(o => o.Application).ThenInclude(a => a.Job).ThenInclude(j => j.Company)
                    .Where(o => o.OverdueNotifiedAt == null
                        && o.RespondBy <= now
                        && o.Application.Status == ApplicationStatus.OFFERED)
                    .ToListAsync(ct);
            }

            foreach (var offer in overdueOffers)
            {
                offer.OverdueNotifiedAt = now;
                overdueOffersCount++;

                pendingNotifications.Add(notificationService.Stage(
                    offer.Application.CandidateAccountId,
                    RoleType.CANDIDATE,
                    NotificationType.OFFER_OVERDUE,
                    jobId: offer.Application.JobId,
                    jobTitle: offer.Application.Job.Title,
                    applicationId: offer.ApplicationId,
                    createdAt: now));

                pendingNotifications.Add(notificationService.Stage(
                    offer.Application.Job.Company.OwnerAccountId,
                    RoleType.RECRUITER,
                    NotificationType.OFFER_OVERDUE,
                    jobId: offer.Application.JobId,
                    jobTitle: offer.Application.Job.Title,
                    applicationId: offer.ApplicationId,
                    createdAt: now));
            }

            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }

        await notificationService.TryPushManyAsync(pendingNotifications, ct);
        return new Response.MaintenanceResult(closedJobsCount, overdueOffersCount);
    }
}
