using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.JobService;

public sealed partial class Service(
    AppDbContext db,
    Notifications.INotificationService notificationService,
    IValidator<Request.UpsertJobRequest> saveDraftValidator,
    IValidator<Job> submitValidator,
    IValidator<Request.RejectJobRequest> rejectValidator) : IJobService
{
    private const int RecruiterPageSize = 10;
    private const int PublicPageSize = 6;
    private const int AdminPageSize = 10;

    public async Task<Response.ManagedJobDetail> CreateDraftAsync(
        Guid recruiterAccountId,
        Request.UpsertJobRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(saveDraftValidator, request, ct);

        var company = await db.Companies
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.OwnerAccountId == recruiterAccountId, ct)
            ?? throw new NotFoundException("Company not found.", "COMPANY_NOT_FOUND");

        var now = DateTimeOffset.UtcNow;
        var job = new Job
        {
            JobId = Guid.NewGuid(),
            CompanyId = company.CompanyId,
            Status = JobStatus.DRAFT,
            CreatedAt = now
        };

        ApplyEditableFields(job, request);
        db.Jobs.Add(job);
        await db.SaveChangesAsync(ct);

        return MapManagedDetail(job, company);
    }

    public async Task<Response.ManagedJobDetail> UpdateAsync(
        Guid recruiterAccountId,
        Guid jobId,
        Request.UpsertJobRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(saveDraftValidator, request, ct);

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

        var job = await db.LockJobAsync(jobId, ct);
        if (job is null || job.Company.OwnerAccountId != recruiterAccountId)
        {
            throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
        }

        if (job.Status is not (JobStatus.DRAFT or JobStatus.REJECTED))
        {
            throw new ConflictException("Chỉ sửa được tin nháp hoặc tin bị từ chối.", "INVALID_STATUS");
        }

        if (job.Requirements.Count > 0)
        {
            db.JobRequirements.RemoveRange(job.Requirements);
            job.Requirements.Clear();
        }

        ApplyEditableFields(job, request);
        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return MapManagedDetail(job, job.Company);
    }

    public async Task<Response.ManagedJobDetail> SubmitAsync(
        Guid recruiterAccountId,
        Guid jobId,
        CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

        var job = await db.LockJobAsync(jobId, ct);
        if (job is null || job.Company.OwnerAccountId != recruiterAccountId)
        {
            throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
        }

        // BR-009: check company verification FIRST before validating job content
        if (job.Company.Status != VerificationStatus.APPROVED)
        {
            throw new UnprocessableEntityException(
                "Doanh nghiệp chưa được xác minh nên chưa thể gửi tin đi duyệt.",
                "COMPANY_NOT_VERIFIED");
        }

        if (job.Status is not (JobStatus.DRAFT or JobStatus.REJECTED))
        {
            throw new ConflictException("Chỉ gửi duyệt được tin nháp hoặc tin bị từ chối.", "INVALID_STATUS");
        }

        await ValidationHelper.ValidateOrThrowAsync(submitValidator, job, ct);

        job.Status = JobStatus.PENDING_REVIEW;
        job.SubmittedAt = DateTimeOffset.UtcNow;
        job.ReviewedByAccountId = null;
        job.ReviewedAt = null;
        job.RejectReason = null;

        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return MapManagedDetail(job, job.Company);
    }

    public async Task<Response.ManagedJobDetail> CloseAsync(
        Guid recruiterAccountId,
        Guid jobId,
        CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

        var job = await db.LockJobAsync(jobId, ct);
        if (job is null || job.Company.OwnerAccountId != recruiterAccountId)
        {
            throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
        }

        if (job.Status != JobStatus.PUBLISHED)
        {
            throw new ConflictException("Chỉ đóng được tin đang đăng.", "INVALID_STATUS");
        }

        job.Status = JobStatus.CLOSED;
        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return MapManagedDetail(job, job.Company);
    }

    public async Task<Response.ManagedJobDetail> CopyAsync(
        Guid recruiterAccountId,
        Guid jobId,
        CancellationToken ct)
    {
        var source = await db.Jobs
            .AsNoTracking()
            .Include(j => j.Company)
            .Include(j => j.Requirements)
            .FirstOrDefaultAsync(j => j.JobId == jobId && j.Company.OwnerAccountId == recruiterAccountId, ct)
            ?? throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");

        var newJobId = Guid.NewGuid();
        var copy = new Job
        {
            JobId = newJobId,
            CompanyId = source.CompanyId,
            Title = source.Title,
            Description = source.Description,
            Skills = [.. source.Skills],
            WorkSchedule = source.WorkSchedule,
            EmploymentType = source.EmploymentType,
            WorkMode = source.WorkMode,
            Location = source.Location,
            IsSalaryNegotiable = source.IsSalaryNegotiable,
            SalaryMin = source.IsSalaryNegotiable ? null : source.SalaryMin,
            SalaryMax = source.IsSalaryNegotiable ? null : source.SalaryMax,
            Deadline = source.Deadline,
            Status = JobStatus.DRAFT,
            CreatedAt = DateTimeOffset.UtcNow,
            Requirements = source.Requirements
                .OrderBy(r => r.SortOrder)
                .Select((r, idx) => new JobRequirement
                {
                    JobRequirementId = Guid.NewGuid(),
                    JobId = newJobId,
                    Content = r.Content,
                    IsRequired = r.IsRequired,
                    SortOrder = (short)idx
                })
                .ToList()
        };

        db.Jobs.Add(copy);
        await db.SaveChangesAsync(ct);

        return MapManagedDetail(copy, source.Company);
    }

    public async Task ApproveAsync(Guid adminAccountId, Guid jobId, CancellationToken ct)
    {
        Notifications.PendingNotification pending;
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

        var job = await db.LockJobAsync(jobId, ct);
        if (job is null || job.Status == JobStatus.DRAFT)
        {
            throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
        }

        if (job.Status != JobStatus.PENDING_REVIEW)
        {
            throw new ConflictException("Tin không còn ở trạng thái chờ duyệt.", "INVALID_STATUS");
        }

        var now = DateTimeOffset.UtcNow;
        if (!job.Deadline.HasValue || job.Deadline.Value <= now)
        {
            throw new UnprocessableEntityException("Tin đã quá hạn nộp hồ sơ.", "JOB_DEADLINE_PASSED");
        }

        job.Status = JobStatus.PUBLISHED;
        job.ReviewedByAccountId = adminAccountId;
        job.ReviewedAt = now;
        job.RejectReason = null;

        pending = notificationService.Stage(
            job.Company.OwnerAccountId,
            RoleType.RECRUITER,
            NotificationType.JOB_APPROVED,
            jobId: job.JobId,
            jobTitle: job.Title,
            createdAt: now);

        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        await notificationService.TryPushAsync(pending, ct);
    }

    public async Task RejectAsync(Guid adminAccountId, Guid jobId, Request.RejectJobRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(rejectValidator, request, ct);

        Notifications.PendingNotification pending;
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

        var job = await db.LockJobAsync(jobId, ct);
        if (job is null || job.Status == JobStatus.DRAFT)
        {
            throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
        }

        if (job.Status != JobStatus.PENDING_REVIEW)
        {
            throw new ConflictException("Tin không còn ở trạng thái chờ duyệt.", "INVALID_STATUS");
        }

        var now = DateTimeOffset.UtcNow;
        job.Status = JobStatus.REJECTED;
        job.ReviewedByAccountId = adminAccountId;
        job.ReviewedAt = now;
        job.RejectReason = request.Reason.Trim();

        pending = notificationService.Stage(
            job.Company.OwnerAccountId,
            RoleType.RECRUITER,
            NotificationType.JOB_REJECTED,
            jobId: job.JobId,
            jobTitle: job.Title,
            createdAt: now);

        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        await notificationService.TryPushAsync(pending, ct);
    }

    private void ApplyEditableFields(Job job, Request.UpsertJobRequest request)
    {
        job.Title = request.Title.Trim();
        job.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        job.Skills = request.Skills?
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToArray() ?? [];
        job.WorkSchedule = string.IsNullOrWhiteSpace(request.WorkSchedule) ? null : request.WorkSchedule.Trim();
        job.EmploymentType = request.EmploymentType;
        job.WorkMode = request.WorkMode;
        job.Location = string.IsNullOrWhiteSpace(request.Location) ? null : request.Location.Trim();
        job.IsSalaryNegotiable = request.IsSalaryNegotiable;
        job.SalaryMin = request.IsSalaryNegotiable ? null : request.SalaryMin;
        job.SalaryMax = request.IsSalaryNegotiable ? null : request.SalaryMax;
        job.Deadline = request.Deadline?.ToUniversalTime();

        var newRequirements = (request.Requirements ?? [])
            .Where(r => r is not null)
            .Select((r, idx) => new JobRequirement
            {
                JobRequirementId = Guid.NewGuid(),
                JobId = job.JobId,
                Content = (r.Content ?? string.Empty).Trim(),
                IsRequired = r.IsRequired,
                SortOrder = (short)idx
            })
            .ToList();

        foreach (var req in newRequirements)
        {
            job.Requirements.Add(req);
            if (db.Entry(job).State != EntityState.Added)
            {
                db.JobRequirements.Add(req);
            }
        }
    }

    private static Response.ManagedJobDetail MapManagedDetail(Job job, Company company) => new()
    {
        JobId = job.JobId,
        Title = job.Title,
        Description = job.Description,
        Skills = job.Skills,
        Requirements = job.Requirements
            .OrderBy(r => r.SortOrder)
            .Select(r => new Response.JobRequirementDto
            {
                JobRequirementId = r.JobRequirementId,
                Content = r.Content,
                IsRequired = r.IsRequired
            })
            .ToList(),
        WorkSchedule = job.WorkSchedule,
        EmploymentType = job.EmploymentType,
        WorkMode = job.WorkMode,
        Location = job.Location,
        IsSalaryNegotiable = job.IsSalaryNegotiable,
        SalaryMin = job.SalaryMin,
        SalaryMax = job.SalaryMax,
        Deadline = job.Deadline,
        Company = new Response.CompanyInfoDto
        {
            Name = company.Name,
            Address = company.Address,
            Website = company.Website,
            Description = company.Description
        },
        Status = job.Status,
        RejectReason = job.Status == JobStatus.REJECTED ? job.RejectReason : null,
        SubmittedAt = job.SubmittedAt
    };
}
