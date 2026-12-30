using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.ApplicationService.Validator;
using FWork.Service.Exceptions;
using FWork.Service.InterviewService.Validator;
using FWork.Service.Test.Application;
using FWork.Service.Test.Common;
using FWork.Service.Test.Notification;
using Microsoft.Extensions.Logging.Abstractions;
using Applications = FWork.Service.ApplicationService;
using Interviews = FWork.Service.InterviewService;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.Test.Interview;

public sealed class InterviewValidatorAndServiceTests
{
    [Fact]
    public void ScheduleInterviewValidator_EnforcesLocationForInPersonMode()
    {
        var validator = new ScheduleInterviewRequestValidator();

        var emptyLocation = validator.Validate(new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(1),
            Mode = InterviewMode.IN_PERSON,
            Location = ""
        });
        Assert.False(emptyLocation.IsValid);
        Assert.Contains(emptyLocation.Errors, e => e.PropertyName == "Location");

        var tooLongLocation = validator.Validate(new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(1),
            Mode = InterviewMode.IN_PERSON,
            Location = new string('A', 301)
        });
        Assert.False(tooLongLocation.IsValid);

        var validInPerson = validator.Validate(new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(1),
            Mode = InterviewMode.IN_PERSON,
            Location = "123 Nguyen Hue, Q1, TP. HCM"
        });
        Assert.True(validInPerson.IsValid);

        var badOnlineUrl = validator.Validate(new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(1),
            Mode = InterviewMode.ONLINE,
            Location = "javascript:alert(1)"
        });
        Assert.False(badOnlineUrl.IsValid);

        var invalidEnum = validator.Validate(new Interviews.Request.ScheduleInterviewRequest
        {
            StartsAt = DateTimeOffset.UtcNow.AddDays(1),
            Mode = (InterviewMode)99,
            Location = "HCM"
        });
        Assert.False(invalidEnum.IsValid);
        Assert.Contains(invalidEnum.Errors, e => e.PropertyName == "Mode");
    }

    [Fact]
    public async Task PastInterview_CannotBeConfirmed_RescheduleRequested_OrRescheduled()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var now = DateTimeOffset.UtcNow;
        var candId = Guid.NewGuid();
        var recId = Guid.NewGuid();
        var compId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var appId = Guid.NewGuid();
        var interviewId = Guid.NewGuid();

        db.Accounts.AddRange(
            new Account { AccountId = candId, Email = "c@example.com", PasswordHash = "h", FullName = "Cand", CreatedAt = now },
            new Account { AccountId = recId, Email = "r@example.com", PasswordHash = "h", FullName = "Rec", CreatedAt = now });
        db.Companies.Add(new Company { CompanyId = compId, OwnerAccountId = recId, Name = "Comp", TaxCode = "MST-1", Address = "HCM", Status = VerificationStatus.APPROVED, SubmittedAt = now });
        db.Jobs.Add(new FWork.Repository.Entities.Job { JobId = jobId, CompanyId = compId, Title = "Dev", Status = JobStatus.PUBLISHED, Deadline = now.AddDays(10), CreatedAt = now });
        db.Applications.Add(new FWork.Repository.Entities.Application
        {
            ApplicationId = appId,
            JobId = jobId,
            CandidateAccountId = candId,
            IsAiAllowed = false,
            AiConsentVersion = "v1",
            Status = ApplicationStatus.INTERVIEW,
            SubmittedAt = now.AddDays(-3),
            StatusChangedAt = now.AddDays(-2)
        });
        db.Interviews.Add(new FWork.Repository.Entities.Interview
        {
            InterviewId = interviewId,
            ApplicationId = appId,
            StartsAt = now.AddHours(-2),
            Mode = InterviewMode.ONLINE,
            Location = "https://meet.example.com/old",
            Status = InterviewStatus.PENDING
        });
        await db.SaveChangesAsync();

        var notif = new Notifications.Service(db, new RecordingRealtimeService(), NullLogger<Notifications.Service>.Instance);
        var appService = new Applications.Service(
            db, notif, new FakeFileStorageService(),
            new WithdrawRequestValidator(), new RejectApplicationRequestValidator(), new UpdateInternalNoteRequestValidator(),
            new SendOfferRequestValidator(), new WithdrawOfferRequestValidator(), new DeclineOfferRequestValidator());
        var interviewService = new Interviews.Service(
            db, appService, notif,
            new ScheduleInterviewRequestValidator(), new FeedbackRequestValidator(), new RequestRescheduleRequestValidator());

        await Assert.ThrowsAsync<ConflictException>(() => interviewService.ConfirmAsync(candId, interviewId, CancellationToken.None));
        await Assert.ThrowsAsync<ConflictException>(() =>
            interviewService.RequestRescheduleAsync(candId, interviewId, new Interviews.Request.RequestRescheduleRequest { Reason = "Late" }, CancellationToken.None));
        await Assert.ThrowsAsync<ConflictException>(() =>
            interviewService.RescheduleAsync(recId, interviewId, new Interviews.Request.ScheduleInterviewRequest
            {
                StartsAt = now.AddDays(2),
                Mode = InterviewMode.ONLINE,
                Location = "https://meet.example.com/new"
            }, CancellationToken.None));
    }
}
