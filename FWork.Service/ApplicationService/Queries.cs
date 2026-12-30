using System.Text.Json;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.ApplicationService;

public sealed partial class Service
{
    public async Task<PagedResult<Response.CandidateApplicationSummary>> GetCandidateApplicationsAsync(
        Guid candidateAccountId,
        string? group,
        Guid? jobId,
        int page,
        CancellationToken ct)
    {
        var query = db.Applications
            .AsNoTracking()
            .Where(a => a.CandidateAccountId == candidateAccountId);

        if (jobId.HasValue)
        {
            query = query.Where(a => a.JobId == jobId.Value);
        }

        if (!string.IsNullOrWhiteSpace(group))
        {
            var normalized = group.Trim().ToUpperInvariant();
            if (normalized == "ACTIVE")
            {
                query = query.Where(a => ApplicationStateMachine.ActiveStatuses.Contains(a.Status));
            }
            else if (normalized == "ENDED")
            {
                query = query.Where(a => ApplicationStateMachine.EndedStatuses.Contains(a.Status));
            }
            else
            {
                throw new FieldValidationException([new FieldError("group", "Nhóm trạng thái chỉ nhận ACTIVE hoặc ENDED.")]);
            }
        }

        return await query
            .OrderByDescending(a => a.SubmittedAt)
            .ThenByDescending(a => a.ApplicationId)
            .Select(a => new Response.CandidateApplicationSummary
            {
                ApplicationId = a.ApplicationId,
                JobId = a.JobId,
                JobTitle = a.Job.Title,
                CompanyName = a.Job.Company.Name,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt,
                StatusChangedAt = a.StatusChangedAt
            })
            .ToPagedResultAsync(page, DefaultPageSize, ct);
    }

    public async Task<Response.CandidateApplicationDetail> GetCandidateDetailAsync(
        Guid candidateAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        var app = await db.Applications
            .AsNoTracking()
            .Include(a => a.Job).ThenInclude(j => j.Company)
            .Include(a => a.Cv)
            .Include(a => a.StatusHistory)
            .Include(a => a.Interviews)
            .Include(a => a.Offer)
            .FirstOrDefaultAsync(a =>
                a.ApplicationId == applicationId
                && a.CandidateAccountId == candidateAccountId, ct)
            ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

        return new Response.CandidateApplicationDetail
        {
            ApplicationId = app.ApplicationId,
            JobId = app.JobId,
            JobTitle = app.Job.Title,
            CompanyName = app.Job.Company.Name,
            Status = app.Status,
            SubmittedAt = app.SubmittedAt,
            Cv = app.Cv is null ? null : new Response.CvSummaryDto
            {
                Name = app.Cv.Name,
                HasText = !string.IsNullOrWhiteSpace(app.Cv.TextContent)
            },
            CoverLetter = app.CoverLetter,
            IsAiAllowed = app.IsAiAllowed,
            History = app.StatusHistory
                .OrderBy(h => h.ChangedAt)
                .ThenBy(h => h.ToStatus)
                .Select(h => new Response.StatusHistoryDto
                {
                    Status = h.ToStatus,
                    ChangedBy = ResolveChangedByRole(app.CandidateAccountId, h.ChangedByAccountId),
                    Reason = h.Reason,
                    ChangedAt = h.ChangedAt
                })
                .ToList(),
            Interviews = app.Interviews
                .OrderBy(i => i.StartsAt)
                .ThenBy(i => i.InterviewId)
                .Select(i => new Response.CandidateInterviewDto
                {
                    InterviewId = i.InterviewId,
                    StartsAt = i.StartsAt,
                    Mode = i.Mode,
                    Location = i.Location,
                    Note = i.Note,
                    Status = i.Status,
                    RescheduleReason = i.RescheduleReason
                })
                .ToList(),
            Offer = app.Offer is null ? null : new Response.OfferDto
            {
                Salary = app.Offer.Salary,
                StartDate = app.Offer.StartDate,
                RespondBy = app.Offer.RespondBy,
                Message = app.Offer.Message
            }
        };
    }

    public async Task<Response.FileDownloadResult> DownloadCandidateCvAsync(
        Guid candidateAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        var app = await db.Applications
            .AsNoTracking()
            .Include(a => a.Cv)
            .FirstOrDefaultAsync(a =>
                a.ApplicationId == applicationId
                && a.CandidateAccountId == candidateAccountId, ct)
            ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

        return await OpenCvAndLogAsync(candidateAccountId, app.Cv, ct);
    }

    public async Task<PagedResult<Response.RecruiterApplicationSummary>> GetRecruiterJobApplicationsAsync(
        Guid recruiterAccountId,
        Guid jobId,
        ApplicationStatus? status,
        int page,
        CancellationToken ct)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value))
        {
            throw new FieldValidationException([new FieldError("status", "Trạng thái hồ sơ không hợp lệ.")]);
        }

        var ownsJob = await db.Jobs
            .AsNoTracking()
            .AnyAsync(j => j.JobId == jobId && j.Company.OwnerAccountId == recruiterAccountId, ct);

        if (!ownsJob)
        {
            throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
        }

        var query = db.Applications
            .AsNoTracking()
            .Where(a => a.JobId == jobId);

        if (status.HasValue)
        {
            query = query.Where(a => a.Status == status.Value);
        }

        // BR-037 / UC-14: oldest submitted first, NO AI score, NO sort parameter
        return await query
            .OrderBy(a => a.SubmittedAt)
            .ThenBy(a => a.ApplicationId)
            .Select(a => new Response.RecruiterApplicationSummary
            {
                ApplicationId = a.ApplicationId,
                CandidateName = a.CandidateAccount.FullName,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt
            })
            .ToPagedResultAsync(page, DefaultPageSize, ct);
    }

    public async Task<Response.RecruiterApplicationDetail> GetRecruiterDetailAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        var app = await db.Applications
            .AsNoTracking()
            .Include(a => a.Job).ThenInclude(j => j.Company)
            .Include(a => a.CandidateAccount)
            .Include(a => a.Cv)
            .Include(a => a.StatusHistory)
            .Include(a => a.Interviews)
            .Include(a => a.Offer)
            .Include(a => a.AiTasks)
            .FirstOrDefaultAsync(a =>
                a.ApplicationId == applicationId
                && a.Job.Company.OwnerAccountId == recruiterAccountId, ct)
            ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

        return new Response.RecruiterApplicationDetail
        {
            ApplicationId = app.ApplicationId,
            JobId = app.JobId,
            JobTitle = app.Job.Title,
            CandidateName = app.CandidateAccount.FullName,
            Status = app.Status,
            SubmittedAt = app.SubmittedAt,
            Cv = app.Cv is null ? null : new Response.CvSummaryDto
            {
                Name = app.Cv.Name,
                HasText = !string.IsNullOrWhiteSpace(app.Cv.TextContent)
            },
            CoverLetter = app.CoverLetter,
            InternalNote = app.InternalNote,
            History = app.StatusHistory
                .OrderBy(h => h.ChangedAt)
                .ThenBy(h => h.ToStatus)
                .Select(h => new Response.StatusHistoryDto
                {
                    Status = h.ToStatus,
                    ChangedBy = ResolveChangedByRole(app.CandidateAccountId, h.ChangedByAccountId),
                    Reason = h.Reason,
                    ChangedAt = h.ChangedAt
                })
                .ToList(),
            Interviews = app.Interviews
                .OrderBy(i => i.StartsAt)
                .ThenBy(i => i.InterviewId)
                .Select(i => new Response.RecruiterInterviewDto
                {
                    InterviewId = i.InterviewId,
                    StartsAt = i.StartsAt,
                    Mode = i.Mode,
                    Location = i.Location,
                    Note = i.Note,
                    Status = i.Status,
                    RescheduleReason = i.RescheduleReason,
                    Feedback = i.Feedback
                })
                .ToList(),
            Offer = app.Offer is null ? null : new Response.OfferDto
            {
                Salary = app.Offer.Salary,
                StartDate = app.Offer.StartDate,
                RespondBy = app.Offer.RespondBy,
                Message = app.Offer.Message
            },
            AiAnalysis = BuildAiAnalysis(app)
        };
    }

    public async Task<Response.FileDownloadResult> DownloadRecruiterCvAsync(
        Guid recruiterAccountId,
        Guid applicationId,
        CancellationToken ct)
    {
        var app = await db.Applications
            .AsNoTracking()
            .Include(a => a.Job).ThenInclude(j => j.Company)
            .Include(a => a.Cv)
            .FirstOrDefaultAsync(a =>
                a.ApplicationId == applicationId
                && a.Job.Company.OwnerAccountId == recruiterAccountId, ct)
            ?? throw new NotFoundException("Application not found.", "APPLICATION_NOT_FOUND");

        return await OpenCvAndLogAsync(recruiterAccountId, app.Cv, ct);
    }

    private async Task<Response.FileDownloadResult> OpenCvAndLogAsync(
        Guid viewerAccountId,
        Cv? cv,
        CancellationToken ct)
    {
        if (cv is null)
        {
            throw new NotFoundException("CV not found.", "CV_NOT_FOUND");
        }

        var stream = await fileStorageService.OpenReadAsync(cv.StorageKey, ct)
            ?? throw new NotFoundException("CV file not found.", "CV_NOT_FOUND");

        db.AccessLogs.Add(new AccessLog
        {
            AccessLogId = Guid.NewGuid(),
            AccountId = viewerAccountId,
            ResourceType = AccessLogResourceType.CV,
            ResourceId = cv.CvId,
            AccessedAt = DateTimeOffset.UtcNow
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }

        var rawName = cv.Name
            .Replace('/', '_')
            .Replace('\\', '_')
            .Replace('\r', '_')
            .Replace('\n', '_')
            .Replace('"', '_')
            .Trim();
        if (string.IsNullOrEmpty(rawName))
        {
            rawName = "cv";
        }
        var fileName = rawName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            ? rawName
            : $"{rawName}.pdf";

        return new Response.FileDownloadResult(stream, fileName);
    }

    private static string ResolveChangedByRole(Guid candidateAccountId, Guid changedByAccountId)
        => changedByAccountId == candidateAccountId ? RoleType.CANDIDATE.ToString() : RoleType.RECRUITER.ToString();

    private static Response.AiAnalysisDto? BuildAiAnalysis(Application app)
    {
        if (app.Cv is null)
        {
            return null;
        }

        if (!app.IsAiAllowed)
        {
            return new Response.AiAnalysisDto { Status = "NO_CONSENT", Result = null };
        }

        if (string.IsNullOrWhiteSpace(app.Cv.TextContent))
        {
            return new Response.AiAnalysisDto { Status = "CV_UNREADABLE", Result = null };
        }

        var task = app.AiTasks.FirstOrDefault(t => t.Type == AiTaskType.APPLICATION_SCREENING);
        if (task is null)
        {
            return new Response.AiAnalysisDto { Status = AiTaskStatus.QUEUED.ToString(), Result = null };
        }

        JsonElement? parsedResult = null;
        if (task.Status == AiTaskStatus.SUCCEEDED && !string.IsNullOrWhiteSpace(task.Result))
        {
            try
            {
                using var doc = JsonDocument.Parse(task.Result);
                parsedResult = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                return new Response.AiAnalysisDto { Status = AiTaskStatus.FAILED.ToString(), Result = null };
            }
        }

        return new Response.AiAnalysisDto
        {
            Status = task.Status.ToString(),
            Result = parsedResult
        };
    }
}
