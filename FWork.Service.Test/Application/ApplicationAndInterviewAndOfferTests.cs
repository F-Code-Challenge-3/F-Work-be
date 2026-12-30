using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.ApplicationService.Validator;
using FWork.Service.Exceptions;
using FWork.Service.InterviewService.Validator;
using FWork.Service.Test.Common;
using FWork.Service.Test.Notification;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Applications = FWork.Service.ApplicationService;
using Interviews = FWork.Service.InterviewService;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.Test.Application;

public sealed class ApplicationAndInterviewAndOfferTests
{
    [Fact]
    public void Only_documented_transitions_are_allowed_for_each_role()
    {
        foreach (var from in Enum.GetValues<ApplicationStatus>())
        foreach (var to in Enum.GetValues<ApplicationStatus>())
        foreach (var role in Enum.GetValues<RoleType>())
        {
            var beforeOffer = from is ApplicationStatus.SUBMITTED or ApplicationStatus.SCREENING
                or ApplicationStatus.ASSESSMENT or ApplicationStatus.INTERVIEW;
            var allowed = role switch
            {
                RoleType.CANDIDATE => (beforeOffer && to == ApplicationStatus.WITHDRAWN) ||
                    (from == ApplicationStatus.OFFERED && to is ApplicationStatus.HIRED or ApplicationStatus.NO_AGREEMENT),
                RoleType.RECRUITER => to switch
                {
                    ApplicationStatus.REJECTED => beforeOffer,
                    ApplicationStatus.SCREENING => from == ApplicationStatus.SUBMITTED,
                    ApplicationStatus.ASSESSMENT => from == ApplicationStatus.SCREENING,
                    ApplicationStatus.INTERVIEW => from is ApplicationStatus.SCREENING or ApplicationStatus.ASSESSMENT,
                    ApplicationStatus.OFFERED => from == ApplicationStatus.INTERVIEW,
                    ApplicationStatus.NO_AGREEMENT => from == ApplicationStatus.OFFERED,
                    _ => false
                },
                _ => false
            };
            Assert.True(allowed == Applications.ApplicationStateMachine.CanTransition(from, to, role),
                $"{role} {from} to {to}");
        }
    }

    private static (
        Applications.Service AppService,
        Interviews.Service InterviewService,
        Guid CandidateId,
        Guid OtherCandidateId,
        Guid RecruiterId,
        Guid OtherRecruiterId,
        Guid JobId,
        Guid ApplicationId)
        SetupFixture(FWork.Repository.AppDbContext db, bool isAiAllowed = true, string? cvText = "React developer")
    {
        var now = DateTimeOffset.UtcNow;
        var candId = Guid.NewGuid();
        var otherCandId = Guid.NewGuid();
        var recId = Guid.NewGuid();
        var otherRecId = Guid.NewGuid();
        var compId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var cvId = Guid.NewGuid();
        var appId = Guid.NewGuid();

        db.Accounts.AddRange(
            new Account { AccountId = candId, Email = "c@example.com", PasswordHash = "h", FullName = "Cand One", CreatedAt = now },
            new Account { AccountId = otherCandId, Email = "c2@example.com", PasswordHash = "h", FullName = "Cand Two", CreatedAt = now },
            new Account { AccountId = recId, Email = "r@example.com", PasswordHash = "h", FullName = "Rec One", CreatedAt = now },
            new Account { AccountId = otherRecId, Email = "r2@example.com", PasswordHash = "h", FullName = "Rec Two", CreatedAt = now });

        db.Companies.Add(new Company
        {
            CompanyId = compId,
            OwnerAccountId = recId,
            Name = "Tech Corp",
            TaxCode = "MST-1",
            Address = "HCM",
            Status = VerificationStatus.APPROVED,
            SubmittedAt = now
        });

        db.Jobs.Add(new FWork.Repository.Entities.Job
        {
            JobId = jobId,
            CompanyId = compId,
            Title = "Frontend Intern",
            Status = JobStatus.PUBLISHED,
            Deadline = now.AddDays(10),
            CreatedAt = now
        });

        db.Cvs.Add(new Cv
        {
            CvId = cvId,
            AccountId = candId,
            Name = "CV Frontend",
            StorageKey = "fake.pdf",
            FileSize = 1024,
            TextContent = cvText,
            UploadedAt = now
        });

        db.Applications.Add(new FWork.Repository.Entities.Application
        {
            ApplicationId = appId,
            JobId = jobId,
            CandidateAccountId = candId,
            CvId = cvId,
            CoverLetter = "Hi",
            IsAiAllowed = isAiAllowed,
            AiConsentVersion = "v1",
            Status = ApplicationStatus.SUBMITTED,
            InternalNote = "Secret recruiter note",
            SubmittedAt = now,
            StatusChangedAt = now
        });

        db.ApplicationStatusHistories.Add(new ApplicationStatusHistory
        {
            ApplicationId = appId,
            FromStatus = null,
            ToStatus = ApplicationStatus.SUBMITTED,
            ChangedByAccountId = candId,
            ChangedAt = now
        });

        db.SaveChanges();

        var notif = new Notifications.Service(db, new RecordingRealtimeService(), NullLogger<Notifications.Service>.Instance);
        var appService = new Applications.Service(
            db,
            notif,
            new WithdrawRequestValidator(),
            new RejectApplicationRequestValidator(),
            new UpdateInternalNoteRequestValidator(),
            new SendOfferRequestValidator(),
            new WithdrawOfferRequestValidator(),
            new DeclineOfferRequestValidator());

        var interviewService = new Interviews.Service(
            db,
            appService,
            notif,
            new ScheduleInterviewRequestValidator(),
            new FeedbackRequestValidator(),
            new RequestRescheduleRequestValidator());

        return (appService, interviewService, candId, otherCandId, recId, otherRecId, jobId, appId);
    }

    [Fact]
    public async Task OwnershipAndPrivacy_AreEnforced()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (appService, _, candId, otherCandId, recId, otherRecId, _, appId) = SetupFixture(db, isAiAllowed: false);

        // ST-12-02: other candidate gets 404
        await Assert.ThrowsAsync<NotFoundException>(() => appService.GetCandidateDetailAsync(otherCandId, appId, CancellationToken.None));

        // ST-14-02: other recruiter gets 404 for detail
        await Assert.ThrowsAsync<NotFoundException>(() => appService.GetRecruiterDetailAsync(otherRecId, appId, CancellationToken.None));

        // ST-11-06: NO_CONSENT shown for recruiter
        var recDetail = await appService.GetRecruiterDetailAsync(recId, appId, CancellationToken.None);
        Assert.Equal("NO_CONSENT", recDetail.AiAnalysis?.Status);
        Assert.Equal("Secret recruiter note", recDetail.InternalNote);

        // Candidate DTO has no internalNote/feedback/aiAnalysis property at all
        var candProps = typeof(Applications.Response.CandidateApplicationDetail).GetProperties().Select(p => p.Name).ToList();
        Assert.DoesNotContain("InternalNote", candProps);
        Assert.DoesNotContain("AiAnalysis", candProps);

        Assert.NotNull(await appService.GetCandidateDetailAsync(candId, appId, CancellationToken.None));
    }

    [Fact]
    public async Task EndToEnd_Screening_Interview_Offer_Accept_WorksAndBlocksInvalidTransitions()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (appService, interviewService, candId, _, recId, _, _, appId) = SetupFixture(db, isAiAllowed: true, cvText: null);

        // Scanned CV -> CV_UNREADABLE
        var initial = await appService.GetRecruiterDetailAsync(recId, appId, CancellationToken.None);
        Assert.Equal("CV_UNREADABLE", initial.AiAnalysis?.Status);

        // ST-14-03: cannot jump from SUBMITTED to OFFERED
        await Assert.ThrowsAsync<ConflictException>(() =>
            appService.SendOfferAsync(recId, appId, new Applications.Request.SendOfferRequest
            {
                Salary = 5_000_000,
                StartDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
                RespondBy = DateTimeOffset.UtcNow.AddDays(5)
            }, CancellationToken.None));

        // Start screening
        var screened = await appService.StartScreeningAsync(recId, appId, CancellationToken.None);
        Assert.Equal(ApplicationStatus.SCREENING, screened.Status);

        // Schedule interview -> INTERVIEW
        var scheduled = await interviewService.ScheduleAsync(recId, appId, new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(2),
            Mode = InterviewMode.ONLINE,
            Location = "https://meet.example.com/123"
        }, CancellationToken.None);
        Assert.Equal(ApplicationStatus.INTERVIEW, scheduled.Status);
        var interviewId = scheduled.Interviews[0].InterviewId;

        // Second upcoming interview blocked
        await Assert.ThrowsAsync<ConflictException>(() =>
            interviewService.ScheduleAsync(recId, appId, new Interviews.Request.ScheduleInterviewRequest
            {
                StartsAt = DateTimeOffset.UtcNow.AddDays(3),
                Mode = InterviewMode.ONLINE,
                Location = "https://meet.example.com/456"
            }, CancellationToken.None));

        // Candidate confirms -> recruiter reschedules -> back to PENDING (ST-16-01)
        var confirmed = await interviewService.ConfirmAsync(candId, interviewId, CancellationToken.None);
        Assert.Equal(InterviewStatus.CONFIRMED, confirmed.Interviews[0].Status);

        var rescheduled = await interviewService.RescheduleAsync(recId, interviewId, new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(4),
            Mode = InterviewMode.ONLINE,
            Location = "https://meet.example.com/789"
        }, CancellationToken.None);
        Assert.Equal(InterviewStatus.PENDING, rescheduled.Interviews[0].Status);

        // Send offer -> cancels upcoming interview, moves to OFFERED
        var offered = await appService.SendOfferAsync(recId, appId, new Applications.Request.SendOfferRequest
        {
            Salary = 8_000_000,
            StartDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(15)),
            RespondBy = DateTimeOffset.UtcNow.AddDays(5)
        }, CancellationToken.None);
        Assert.Equal(ApplicationStatus.OFFERED, offered.Status);
        Assert.Equal(InterviewStatus.CANCELLED, offered.Interviews[0].Status);

        // ST-17-01: Recruiter cannot accept offer
        await Assert.ThrowsAsync<NotFoundException>(() => appService.AcceptOfferAsync(recId, appId, CancellationToken.None));

        // Overdue offer still acceptable & maintenance notifies once without changing status
        var offerRow = await db.Offers.SingleAsync();
        offerRow.RespondBy = DateTimeOffset.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        var m1 = await appService.RunMaintenanceAsync(CancellationToken.None);
        var m2 = await appService.RunMaintenanceAsync(CancellationToken.None);
        Assert.Equal(1, m1.OverdueOffersNotifiedCount);
        Assert.Equal(0, m2.OverdueOffersNotifiedCount);
        Assert.Equal(2, await db.Notifications.CountAsync(n => n.Type == NotificationType.OFFER_OVERDUE));

        var hired = await appService.AcceptOfferAsync(candId, appId, CancellationToken.None);
        Assert.Equal(ApplicationStatus.HIRED, hired.Status);
        Assert.Equal(5, hired.History.Count);
    }

    [Fact]
    public async Task Withdraw_CancelsUpcomingInterview_AndBlocksFurtherActions()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (appService, interviewService, candId, _, recId, _, _, appId) = SetupFixture(db);

        await appService.StartScreeningAsync(recId, appId, CancellationToken.None);
        await interviewService.ScheduleAsync(recId, appId, new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(2),
            Mode = InterviewMode.IN_PERSON,
            Location = "HCM Office"
        }, CancellationToken.None);

        var withdrawn = await appService.WithdrawAsync(candId, appId, new Applications.Request.WithdrawRequest { Reason = "Got another offer" }, CancellationToken.None);
        Assert.Equal(ApplicationStatus.WITHDRAWN, withdrawn.Status);
        Assert.Equal(InterviewStatus.CANCELLED, withdrawn.Interviews[0].Status);

        // ST-13-01: Recruiter cannot reject or withdraw after WITHDRAWN
        await Assert.ThrowsAsync<ConflictException>(() =>
            appService.RejectAsync(recId, appId, new Applications.Request.RejectApplicationRequest { Reason = "No" }, CancellationToken.None));
    }

    [Fact]
    public async Task Maintenance_ClosesExpiredPublishedAndHiddenJobs()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (appService, _, _, _, _, _, jobId, _) = SetupFixture(db);

        var job = await db.Jobs.FindAsync(jobId);
        job!.Deadline = DateTimeOffset.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync();

        var result = await appService.RunMaintenanceAsync(CancellationToken.None);
        Assert.Equal(1, result.ClosedJobsCount);

        var reloaded = await db.Jobs.FindAsync(jobId);
        Assert.Equal(JobStatus.CLOSED, reloaded!.Status);
    }

    [Fact]
    public void StateMachine_CoversTerminalAndInvalidTransitions()
    {
        Assert.True(Applications.ApplicationStateMachine.CanTransition(ApplicationStatus.SUBMITTED, ApplicationStatus.SCREENING, RoleType.RECRUITER));
        Assert.False(Applications.ApplicationStateMachine.CanTransition(ApplicationStatus.SUBMITTED, ApplicationStatus.SCREENING, RoleType.CANDIDATE));
        Assert.False(Applications.ApplicationStateMachine.CanTransition(ApplicationStatus.OFFERED, ApplicationStatus.WITHDRAWN, RoleType.CANDIDATE));
        Assert.False(Applications.ApplicationStateMachine.CanTransition(ApplicationStatus.HIRED, ApplicationStatus.REJECTED, RoleType.RECRUITER));
        Assert.False(Applications.ApplicationStateMachine.CanTransition(ApplicationStatus.NO_AGREEMENT, ApplicationStatus.OFFERED, RoleType.RECRUITER));
        Assert.False(Applications.ApplicationStateMachine.CanTransition(ApplicationStatus.REJECTED, ApplicationStatus.SCREENING, RoleType.RECRUITER));
        Assert.False(Applications.ApplicationStateMachine.CanTransition(ApplicationStatus.WITHDRAWN, ApplicationStatus.SCREENING, RoleType.RECRUITER));
    }

    [Fact]
    public async Task CorruptedAiTaskJson_ReturnsFailedInsteadOf500()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (appService, _, _, _, recId, _, _, appId) = SetupFixture(db, isAiAllowed: true, cvText: "React dev");

        var cv = await db.Cvs.SingleAsync();
        cv.Name = "CV/2026\\Backend";
        db.AiTasks.Add(new AiTask
        {
            AiTaskId = Guid.NewGuid(),
            ApplicationId = appId,
            Type = AiTaskType.APPLICATION_SCREENING,
            Status = AiTaskStatus.SUCCEEDED,
            Result = "{corrupted-json",
            RunAfter = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var detail = await appService.GetRecruiterDetailAsync(recId, appId, CancellationToken.None);
        Assert.Equal("FAILED", detail.AiAnalysis?.Status);
        Assert.Null(detail.AiAnalysis?.Result);
    }
}
