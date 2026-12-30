using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using FWork.API.Extensions;
using FWork.API.Filters;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.ApplicationService.Validator;
using FWork.Service.Exceptions;
using FWork.Service.InterviewService.Validator;
using FWork.Service.JobService.Validator;
using FWork.Service.Test.Application;
using FWork.Service.Test.Notification;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Applications = FWork.Service.ApplicationService;
using Jobs = FWork.Service.JobService;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.Test.Common;

public sealed class NpgsqlTranslationAndContractTests
{
    private static AppDbContext CreateNpgsqlModelOnlyContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=fwork_model_check;Username=postgres;Password=postgres")
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public void EfModel_HasNoPendingModelChanges()
    {
        using var db = CreateNpgsqlModelOnlyContext();
        Assert.False(db.Database.HasPendingModelChanges(),
            "EF Core model differs from the latest migration snapshot.");
    }

    [Fact]
    public void SearchPublicQuery_SkillILike_TranslatesToValidPostgresSql()
    {
        using var db = CreateNpgsqlModelOnlyContext();
        var now = DateTimeOffset.UtcNow;
        var pattern = "%react%";

        var sql = db.Jobs
            .AsNoTracking()
            .Where(j => j.Status == JobStatus.PUBLISHED && j.Deadline != null && j.Deadline > now)
            .Where(j => j.Skills.Any(s => EF.Functions.ILike(s, pattern, "\\")))
            .OrderByDescending(j => j.ReviewedAt)
            .ThenByDescending(j => j.CreatedAt)
            .ThenByDescending(j => j.JobId)
            .Select(j => new Jobs.Response.PublicJobSummary
            {
                JobId = j.JobId,
                Title = j.Title,
                CompanyName = j.Company.Name,
                Skills = j.Skills,
                EmploymentType = j.EmploymentType,
                WorkMode = j.WorkMode,
                Location = j.Location,
                SalaryMin = j.IsSalaryNegotiable ? null : j.SalaryMin,
                SalaryMax = j.IsSalaryNegotiable ? null : j.SalaryMax,
                Deadline = j.Deadline
            })
            .ToQueryString();

        Assert.NotEmpty(sql);
        Assert.Contains("ILIKE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AllCriticalQueries_TranslateToPostgresSql()
    {
        using var db = CreateNpgsqlModelOnlyContext();
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // 1. Public job detail
        var q1 = db.Jobs
            .AsNoTracking()
            .Where(j => j.JobId == id && j.Status == JobStatus.PUBLISHED && j.Deadline != null && j.Deadline > now)
            .Select(j => new Jobs.Response.PublicJobDetail
            {
                JobId = j.JobId,
                Title = j.Title,
                Requirements = j.Requirements
                    .OrderBy(r => r.SortOrder)
                    .Select(r => new Jobs.Response.JobRequirementDto
                    {
                        JobRequirementId = r.JobRequirementId,
                        Content = r.Content,
                        IsRequired = r.IsRequired
                    })
                    .ToList(),
                Company = new Jobs.Response.CompanyInfoDto
                {
                    Name = j.Company.Name,
                    Address = j.Company.Address
                }
            })
            .ToQueryString();
        Assert.NotEmpty(q1);

        // 2. Recruiter job list with ApplicationCount
        var q2 = db.Jobs
            .AsNoTracking()
            .Where(j => j.Company.OwnerAccountId == id)
            .OrderByDescending(j => j.CreatedAt)
            .ThenByDescending(j => j.JobId)
            .Select(j => new Jobs.Response.RecruiterJobSummary
            {
                JobId = j.JobId,
                Title = j.Title,
                Status = j.Status,
                Deadline = j.Deadline,
                ApplicationCount = j.Applications.Count
            })
            .ToQueryString();
        Assert.NotEmpty(q2);

        // 3. Candidate application list with ActiveStatuses
        var active = FWork.Service.ApplicationService.ApplicationStateMachine.ActiveStatuses;
        var q3 = db.Applications
            .AsNoTracking()
            .Where(a => a.CandidateAccountId == id && active.Contains(a.Status))
            .OrderByDescending(a => a.SubmittedAt)
            .ThenByDescending(a => a.ApplicationId)
            .Select(a => new FWork.Service.ApplicationService.Response.CandidateApplicationSummary
            {
                ApplicationId = a.ApplicationId,
                JobId = a.JobId,
                JobTitle = a.Job.Title,
                CompanyName = a.Job.Company.Name,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt,
                StatusChangedAt = a.StatusChangedAt
            })
            .ToQueryString();
        Assert.NotEmpty(q3);

        // 4. Recruiter application detail with all Includes
        var q4 = db.Applications
            .AsNoTracking()
            .Include(a => a.Job).ThenInclude(j => j.Company)
            .Include(a => a.CandidateAccount)
            .Include(a => a.Cv)
            .Include(a => a.StatusHistory)
            .Include(a => a.Interviews)
            .Include(a => a.Offer)
            .Include(a => a.AiTasks)
            .Where(a => a.ApplicationId == id && a.Job.Company.OwnerAccountId == id)
            .ToQueryString();
        Assert.NotEmpty(q4);

        // 5. Public keyword + location search
        var kw = "dev";
        var q5 = db.Jobs
            .AsNoTracking()
            .Where(j => j.Title.ToLower().Contains(kw) || j.Company.Name.ToLower().Contains(kw))
            .Where(j => j.Location != null && j.Location.ToLower().Contains(kw))
            .ToQueryString();
        Assert.NotEmpty(q5);

        // 6. Notifications list
        var q6 = db.Notifications
            .AsNoTracking()
            .Where(n => n.AccountId == id)
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId)
            .Select(n => new FWork.Service.NotificationService.Response.NotificationItem
            {
                NotificationId = n.NotificationId,
                Role = n.Role,
                Type = n.Type,
                JobId = n.JobId,
                JobTitle = n.Job != null ? n.Job.Title : null,
                ApplicationId = n.ApplicationId,
                IsRead = n.ReadAt != null,
                CreatedAt = n.CreatedAt
            })
            .ToQueryString();
        Assert.NotEmpty(q6);
    }

    [Fact]
    public void JsonTrimmingResolver_TrimsRegularStrings_AndPreservesPasswordWhitespace()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Converters =
            {
                new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false),
                new UtcDateTimeOffsetJsonConverter()
            }
        };
        var trimmingConverter = new TrimmingStringJsonConverter();
        options.TypeInfoResolverChain.Insert(0, new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                typeInfo =>
                {
                    if (typeInfo.Kind != JsonTypeInfoKind.Object) return;
                    foreach (var prop in typeInfo.Properties)
                    {
                        if (prop.PropertyType == typeof(string)
                            && !string.Equals(prop.Name, "password", StringComparison.OrdinalIgnoreCase))
                        {
                            prop.CustomConverter = trimmingConverter;
                        }
                    }
                }
            }
        });

        var req = JsonSerializer.Deserialize<FWork.Service.AuthService.Request.RegisterRequest>(
            """{"fullName":"  Nguyen Van A  ","email":"  user@example.com  ","password":"  secret123  "}""",
            options)!;

        Assert.Equal("Nguyen Van A", req.FullName);
        Assert.Equal("user@example.com", req.Email);
        Assert.Equal("  secret123  ", req.Password);

        // Numeric token for string property throws JsonException (mapped to 400)
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<FWork.Service.AuthService.Request.RegisterRequest>(
                """{"fullName":123,"email":"user@example.com","password":"secret123"}""",
                options));
    }

    [Fact]
    public void DiContainer_ValidatesAllScopesAndRegistrationsOnBuild()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=fwork_di_test;Username=postgres;Password=postgres",
                ["FrontendUrl"] = "http://localhost:5173",
                ["Jwt:SecretKey"] = "0123456789abcdef0123456789abcdef0123456789abcdef",
                ["Jwt:Issuer"] = "FWork",
                ["Jwt:Audience"] = "FWork.Client"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<IHostApplicationLifetime, StubHostApplicationLifetime>();
        services.AddDatabase(config);
        services.AddSignalR();
        services.AddFWorkAuthentication(config);
        services.AddFWorkServices(config);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Jobs.IJobService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Applications.IApplicationService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<FWork.Service.InterviewService.IInterviewService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<FWork.Service.AuthService.IAuthService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<FWork.Service.CandidateProfileService.ICandidateProfileService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Notifications.INotificationService>());
    }

    [Fact]
    public async Task QueryEndpoints_RejectUndefinedEnumsAndInvalidApplicationGroup()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var notif = new Notifications.Service(db, new RecordingRealtimeService(), NullLogger<Notifications.Service>.Instance);
        var jobService = new Jobs.Service(
            db, notif, new SaveDraftJobValidator(), new SubmitJobValidator(), new RejectJobRequestValidator());
        var appService = new Applications.Service(
            db, notif, new FakeFileStorageService(),
            new WithdrawRequestValidator(), new RejectApplicationRequestValidator(), new UpdateInternalNoteRequestValidator(),
            new SendOfferRequestValidator(), new WithdrawOfferRequestValidator(), new DeclineOfferRequestValidator());

        await Assert.ThrowsAsync<FieldValidationException>(() =>
            jobService.SearchPublicAsync(new Jobs.Request.PublicJobQuery { EmploymentType = (EmploymentType)99 }, CancellationToken.None));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            jobService.SearchPublicAsync(new Jobs.Request.PublicJobQuery { WorkMode = (WorkMode)99 }, CancellationToken.None));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            jobService.GetAdminJobsAsync((JobStatus)99, 1, CancellationToken.None));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            jobService.GetRecruiterJobsAsync(Guid.NewGuid(), (JobStatus)99, 1, CancellationToken.None));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            appService.GetCandidateApplicationsAsync(Guid.NewGuid(), "INVALID", null, 1, CancellationToken.None));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            appService.GetRecruiterJobApplicationsAsync(Guid.NewGuid(), Guid.NewGuid(), (ApplicationStatus)99, 1, CancellationToken.None));
    }

    [Fact]
    public void NullableDateValidators_EmitSingleErrorWhenNull()
    {
        var offerResult = new SendOfferRequestValidator().Validate(new Applications.Request.SendOfferRequest
        {
            Salary = 10_000_000,
            StartDate = null,
            RespondBy = null
        });
        Assert.Single(offerResult.Errors, e => e.PropertyName == "StartDate");
        Assert.Single(offerResult.Errors, e => e.PropertyName == "RespondBy");

        var interviewResult = new ScheduleInterviewRequestValidator().Validate(new FWork.Service.InterviewService.Request.ScheduleInterviewRequest
        {
            StartsAt = null,
            Mode = InterviewMode.IN_PERSON,
            Location = "HCM"
        });
        Assert.Single(interviewResult.Errors, e => e.PropertyName == "StartsAt");

        var jobResult = new SubmitJobValidator().Validate(new FWork.Repository.Entities.Job
        {
            Title = "Dev",
            Description = "Desc",
            Skills = ["C#"],
            Requirements = [new JobRequirement { Content = "Req", IsRequired = true }],
            WorkSchedule = "Mon-Fri",
            EmploymentType = EmploymentType.FULL_TIME,
            WorkMode = WorkMode.REMOTE,
            IsSalaryNegotiable = true,
            Deadline = null
        });
        Assert.Single(jobResult.Errors, e => e.PropertyName == "Deadline");
    }

    private sealed class StubHostApplicationLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }
}
