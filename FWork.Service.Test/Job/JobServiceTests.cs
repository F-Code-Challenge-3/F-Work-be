using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.Exceptions;
using FWork.Service.JobService.Validator;
using FWork.Service.Test.Common;
using FWork.Service.Test.Notification;
using Microsoft.Extensions.Logging.Abstractions;
using Jobs = FWork.Service.JobService;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.Test.Job;

public sealed class JobServiceTests
{
    private static (Jobs.Service JobService, Guid RecruiterA, Guid RecruiterB, Guid RecruiterPending, Guid Admin)
        SetupSeeded(FWork.Repository.AppDbContext db)
    {
        var adminId = Guid.NewGuid();
        var recA = Guid.NewGuid();
        var recB = Guid.NewGuid();
        var recPending = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.Accounts.AddRange(
            new Account { AccountId = adminId, Email = "admin@example.com", PasswordHash = "h", FullName = "Admin", CreatedAt = now },
            new Account { AccountId = recA, Email = "a@example.com", PasswordHash = "h", FullName = "Rec A", CreatedAt = now },
            new Account { AccountId = recB, Email = "b@example.com", PasswordHash = "h", FullName = "Rec B", CreatedAt = now },
            new Account { AccountId = recPending, Email = "c@example.com", PasswordHash = "h", FullName = "Rec C", CreatedAt = now });

        db.Companies.AddRange(
            new Company { CompanyId = Guid.NewGuid(), OwnerAccountId = recA, Name = "Comp A", TaxCode = "MST-A", Address = "HCM", Status = VerificationStatus.APPROVED, SubmittedAt = now },
            new Company { CompanyId = Guid.NewGuid(), OwnerAccountId = recB, Name = "Comp B", TaxCode = "MST-B", Address = "HN", Status = VerificationStatus.APPROVED, SubmittedAt = now },
            new Company { CompanyId = Guid.NewGuid(), OwnerAccountId = recPending, Name = "Comp C", TaxCode = "MST-C", Address = "DN", Status = VerificationStatus.PENDING, SubmittedAt = now });

        db.SaveChanges();

        var notif = new Notifications.Service(db, new RecordingRealtimeService(), NullLogger<Notifications.Service>.Instance);
        var jobService = new Jobs.Service(
            db,
            notif,
            new SaveDraftJobValidator(),
            new SubmitJobValidator(),
            new RejectJobRequestValidator());

        return (jobService, recA, recB, recPending, adminId);
    }

    private static Jobs.Request.UpsertJobRequest ValidFullJob(
        string title = "Frontend Intern",
        WorkMode workMode = WorkMode.HYBRID,
        string? location = "TP. HCM",
        bool negotiable = false,
        long? min = 4_000_000,
        long? max = 6_000_000,
        DateTimeOffset? deadline = null) => new()
    {
        Title = title,
        Description = "Build web apps with React",
        Skills = ["React", "JavaScript"],
        Requirements = [new Jobs.Request.JobRequirementInput { Content = "Have a React project", IsRequired = true }],
        WorkSchedule = "Mon-Fri",
        EmploymentType = EmploymentType.INTERNSHIP,
        WorkMode = workMode,
        Location = location,
        IsSalaryNegotiable = negotiable,
        SalaryMin = min,
        SalaryMax = max,
        Deadline = deadline ?? DateTimeOffset.UtcNow.AddDays(10)
    };

    [Fact]
    public async Task Submit_UnverifiedCompany_Throws422CompanyNotVerified_BeforeContentValidation()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (jobService, _, _, recPending, _) = SetupSeeded(db);

        // Save draft with only title succeeds (ST-05-02)
        var draft = await jobService.CreateDraftAsync(recPending, new Jobs.Request.UpsertJobRequest { Title = "Draft Job" }, CancellationToken.None);
        Assert.Equal(JobStatus.DRAFT, draft.Status);

        var ex = await Assert.ThrowsAsync<UnprocessableEntityException>(() =>
            jobService.SubmitAsync(recPending, draft.JobId, CancellationToken.None));
        Assert.Equal("COMPANY_NOT_VERIFIED", ex.ErrorCode);
    }

    [Fact]
    public async Task Submit_ValidatesSalaryAndLocationRules()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (jobService, recA, _, _, _) = SetupSeeded(db);

        // min > max fails (ST-07-02)
        var badSalary = await jobService.CreateDraftAsync(recA, ValidFullJob(min: 20_000_000, max: 10_000_000), CancellationToken.None);
        await Assert.ThrowsAsync<FieldValidationException>(() => jobService.SubmitAsync(recA, badSalary.JobId, CancellationToken.None));

        // ONSITE without location fails (ST-07-03)
        var badLocation = await jobService.CreateDraftAsync(recA, ValidFullJob(workMode: WorkMode.ONSITE, location: null), CancellationToken.None);
        await Assert.ThrowsAsync<FieldValidationException>(() => jobService.SubmitAsync(recA, badLocation.JobId, CancellationToken.None));

        // REMOTE without location + negotiable succeeds
        var goodRemote = await jobService.CreateDraftAsync(recA, ValidFullJob(workMode: WorkMode.REMOTE, location: null, negotiable: true, min: null, max: null), CancellationToken.None);
        var submitted = await jobService.SubmitAsync(recA, goodRemote.JobId, CancellationToken.None);
        Assert.Equal(JobStatus.PENDING_REVIEW, submitted.Status);
    }

    [Fact]
    public async Task Lifecycle_Approve_Search_HideDraft_CannotEditPublished_CopyAndClose()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (jobService, recA, recB, _, adminId) = SetupSeeded(db);

        var draft = await jobService.CreateDraftAsync(recA, ValidFullJob(), CancellationToken.None);

        // Admin cannot view DRAFT (UC-27)
        await Assert.ThrowsAsync<NotFoundException>(() => jobService.GetAdminJobDetailAsync(draft.JobId, CancellationToken.None));

        // Submit -> not visible publicly yet (ST-07-01)
        await jobService.SubmitAsync(recA, draft.JobId, CancellationToken.None);
        await Assert.ThrowsAsync<NotFoundException>(() => jobService.GetPublicDetailAsync(draft.JobId, CancellationToken.None));

        // Recruiter B cannot view Recruiter A's job (ST-08-03)
        await Assert.ThrowsAsync<NotFoundException>(() => jobService.GetRecruiterJobDetailAsync(recB, draft.JobId, CancellationToken.None));

        // Approve -> visible publicly
        await jobService.ApproveAsync(adminId, draft.JobId, CancellationToken.None);
        var pub = await jobService.GetPublicDetailAsync(draft.JobId, CancellationToken.None);
        Assert.Equal("Frontend Intern", pub.Title);

        // Cannot edit PUBLISHED (ST-08-02)
        await Assert.ThrowsAsync<ConflictException>(() =>
            jobService.UpdateAsync(recA, draft.JobId, ValidFullJob(title: "Hacked"), CancellationToken.None));

        // Copy creates DRAFT with requirements
        var copied = await jobService.CopyAsync(recA, draft.JobId, CancellationToken.None);
        Assert.Equal(JobStatus.DRAFT, copied.Status);
        Assert.NotEqual(draft.JobId, copied.JobId);
        Assert.Single(copied.Requirements);

        // Create negotiable job, verify minSalary keeps negotiable
        var neg = await jobService.CreateDraftAsync(recA, ValidFullJob(title: "Neg Job", workMode: WorkMode.REMOTE, location: null, negotiable: true), CancellationToken.None);
        await jobService.SubmitAsync(recA, neg.JobId, CancellationToken.None);
        await jobService.ApproveAsync(adminId, neg.JobId, CancellationToken.None);

        var filtered = await jobService.SearchPublicAsync(new Jobs.Request.PublicJobQuery { MinSalary = 50_000_000 }, CancellationToken.None);
        Assert.Single(filtered.Items);
        Assert.Equal("Neg Job", filtered.Items[0].Title);

        // Close removes from public search
        await jobService.CloseAsync(recA, draft.JobId, CancellationToken.None);
        await Assert.ThrowsAsync<NotFoundException>(() => jobService.GetPublicDetailAsync(draft.JobId, CancellationToken.None));
    }

    [Fact]
    public async Task AdminApprove_PastDeadline_Throws422()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (jobService, recA, _, _, adminId) = SetupSeeded(db);

        var draft = await jobService.CreateDraftAsync(recA, ValidFullJob(deadline: DateTimeOffset.UtcNow.AddMinutes(5)), CancellationToken.None);
        await jobService.SubmitAsync(recA, draft.JobId, CancellationToken.None);

        var entity = await db.Jobs.FindAsync(draft.JobId);
        entity!.Deadline = DateTimeOffset.UtcNow.AddMinutes(-10);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<UnprocessableEntityException>(() =>
            jobService.ApproveAsync(adminId, draft.JobId, CancellationToken.None));
        Assert.Equal("JOB_DEADLINE_PASSED", ex.ErrorCode);
    }

    [Fact]
    public async Task ResubmitRejectedJob_ClearsReviewMetadata_AndDraftHandlesNullRequirementContent()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (jobService, recA, _, _, adminId) = SetupSeeded(db);

        var draft = await jobService.CreateDraftAsync(recA, new Jobs.Request.UpsertJobRequest
        {
            Title = "Draft With Null Req",
            Requirements = [new Jobs.Request.JobRequirementInput { Content = null!, IsRequired = true }]
        }, CancellationToken.None);
        Assert.Single(draft.Requirements);
        Assert.Equal(string.Empty, draft.Requirements[0].Content);

        await jobService.UpdateAsync(recA, draft.JobId, ValidFullJob(title: "Valid Job"), CancellationToken.None);
        await jobService.SubmitAsync(recA, draft.JobId, CancellationToken.None);
        await jobService.RejectAsync(adminId, draft.JobId, new Jobs.Request.RejectJobRequest { Reason = "Missing detail" }, CancellationToken.None);

        var rejectedEntity = await db.Jobs.FindAsync(draft.JobId);
        Assert.NotNull(rejectedEntity!.ReviewedByAccountId);
        Assert.NotNull(rejectedEntity.ReviewedAt);
        Assert.Equal("Missing detail", rejectedEntity.RejectReason);

        await jobService.SubmitAsync(recA, draft.JobId, CancellationToken.None);
        var resubmitted = await db.Jobs.FindAsync(draft.JobId);
        Assert.Equal(JobStatus.PENDING_REVIEW, resubmitted!.Status);
        Assert.Null(resubmitted.RejectReason);
        Assert.Null(resubmitted.ReviewedByAccountId);
        Assert.Null(resubmitted.ReviewedAt);
    }

    [Fact]
    public async Task Draft_RejectsNullRequirementAndInvalidEnum_AllowsZeroSalaryUntilSubmit()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (jobService, recA, _, _, _) = SetupSeeded(db);

        // Null element inside requirements returns 400 validation error, not 500 NullReferenceException
        var nullReqEx = await Assert.ThrowsAsync<FieldValidationException>(() =>
            jobService.CreateDraftAsync(recA, new Jobs.Request.UpsertJobRequest
            {
                Title = "Draft",
                Requirements = [null!]
            }, CancellationToken.None));
        Assert.Contains(nullReqEx.Errors, e => e.Field.StartsWith("requirements[0]", StringComparison.Ordinal));

        // Undefined enum value rejected
        var badEnumEx = await Assert.ThrowsAsync<FieldValidationException>(() =>
            jobService.CreateDraftAsync(recA, new Jobs.Request.UpsertJobRequest
            {
                Title = "Draft",
                EmploymentType = (EmploymentType)99,
                WorkMode = (WorkMode)99
            }, CancellationToken.None));
        Assert.Contains(badEnumEx.Errors, e => e.Field == "employmentType");
        Assert.Contains(badEnumEx.Errors, e => e.Field == "workMode");

        // Per api-contract/flow-2-job.md: draft allows non-positive salary; submit blocks it
        var draft = await jobService.CreateDraftAsync(recA, ValidFullJob(min: 0, max: 0), CancellationToken.None);
        Assert.Equal(JobStatus.DRAFT, draft.Status);
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            jobService.SubmitAsync(recA, draft.JobId, CancellationToken.None));
    }
}
