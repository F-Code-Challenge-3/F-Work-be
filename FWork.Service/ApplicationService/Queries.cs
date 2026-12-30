using System.Text.Json;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.ApplicationService;

public sealed partial class Service
{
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
            Cv = MapCv(app.Cv),
            CoverLetter = app.CoverLetter,
            IsAiAllowed = app.IsAiAllowed,
            History = MapHistory(app),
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
            Offer = MapOffer(app.Offer)
        };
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
            Cv = MapCv(app.Cv),
            CoverLetter = app.CoverLetter,
            InternalNote = app.InternalNote,
            History = MapHistory(app),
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
            Offer = MapOffer(app.Offer),
            AiAnalysis = BuildAiAnalysis(app)
        };
    }

    private static Response.CvSummaryDto? MapCv(Cv? cv) => cv is null ? null : new()
    {
        Name = cv.Name,
        HasText = !string.IsNullOrWhiteSpace(cv.TextContent)
    };

    private static List<Response.StatusHistoryDto> MapHistory(Application app) => app.StatusHistory
        .OrderBy(h => h.ChangedAt)
        .ThenBy(h => h.ToStatus)
        .Select(h => new Response.StatusHistoryDto
        {
            Status = h.ToStatus,
            ChangedBy = (h.ChangedByAccountId == app.CandidateAccountId ? RoleType.CANDIDATE : RoleType.RECRUITER).ToString(),
            Reason = h.Reason,
            ChangedAt = h.ChangedAt
        })
        .ToList();

    private static Response.OfferDto? MapOffer(Offer? offer) => offer is null ? null : new()
    {
        Salary = offer.Salary,
        StartDate = offer.StartDate,
        RespondBy = offer.RespondBy,
        Message = offer.Message
    };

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
