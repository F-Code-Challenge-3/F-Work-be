using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Text;
using FWork.API;
using FWork.Repository.Entities;
using FWork.Service.ApplicationService;
using FWork.Service.FileStorageService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using FWork.Repository;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FWork.Service.Test.Common;

public sealed class RecruitmentApiTests : IAsyncLifetime
{
    private readonly string password = Guid.NewGuid().ToString("N");
    private readonly string key = Guid.NewGuid().ToString("N");
    private readonly string storageDir = Path.Combine(Path.GetTempPath(), $"fwork-seed-tests-{Guid.NewGuid():N}");
    private AppDbContext db = null!;
    private WebApplicationFactory<Program> factory = null!;

    public async Task InitializeAsync()
    {
        var connection = new NpgsqlConnectionStringBuilder(PostgresFactAttribute.ConnectionString)
        {
            Database = $"fwork_api_{Guid.NewGuid():N}"
        }.ConnectionString;
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();
        await AppDbContextSeedData.SeedAsync(db, Storage(), password);
        db.ChangeTracker.Clear();
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("ConnectionStrings:Default", connection)
            .UseSetting("Seed:Enabled", "false")
            .UseSetting("Jwt:SecretKey", key));
    }

    private LocalFileStorageService Storage() => new(Options.Create(new FileStorageOptions { BasePath = storageDir }));

    public async Task DisposeAsync()
    {
        if (factory != null) await factory.DisposeAsync();
        if (Directory.Exists(storageDir)) Directory.Delete(storageDir, recursive: true);
        if (db == null) return;
        await db.Database.EnsureDeletedAsync();
        await db.DisposeAsync();
    }

    private HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("https://localhost/api/v1/") });

    private async Task<HttpClient> Login(string name)
    {
        var client = Client();
        var login = await client.PostAsJsonAsync("auth/login", new { email = $"{name}@example.com", password });
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        Assert.Contains("secure", cookie.ToLowerInvariant());
        await UseSession(client, login);
        return client;
    }

    private static async Task UseSession(HttpClient client, HttpResponseMessage response)
    {
        var value = await Value(response);
        client.DefaultRequestHeaders.Authorization = new("Bearer", value.GetProperty("accessToken").GetString());
    }

    private static async Task<JsonElement> Value(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
    }

    private async Task<Guid> AddApplication(string candidate, ApplicationStatus status)
    {
        var cv = await db.Cvs.SingleAsync(c => c.Account.Email == $"{candidate}@example.com");
        var application = new FWork.Repository.Entities.Application
        {
            ApplicationId = Guid.NewGuid(), CandidateAccountId = cv.AccountId, CvId = cv.CvId, Status = status,
            JobId = await db.Jobs.Where(j => j.Title.EndsWith("(B2)")).Select(j => j.JobId).SingleAsync(),
            SubmittedAt = DateTimeOffset.UtcNow, StatusChangedAt = DateTimeOffset.UtcNow
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        return application.ApplicationId;
    }

    private static async Task Error(HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        Assert.Equal(expected, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, body.GetProperty("errorCode").GetString());
    }

    [PostgresFact]
    public async Task Register_company_grants_recruiter_on_refresh_and_only_rejected_companies_can_resubmit()
    {
        await AppDbContextSeedData.SeedAsync(db, Storage(), password);
        Assert.Equal(7, await db.Accounts.CountAsync());
        Assert.Equal(7, await db.Jobs.CountAsync());
        Assert.Equal(3, await db.Companies.CountAsync());
        Assert.Equal(3, await db.Cvs.CountAsync());
        foreach (var cv in await db.Cvs.ToListAsync())
            Assert.Equal(cv.FileSize, new FileInfo(Path.Combine(storageDir, cv.StorageKey)).Length);
        using var client = await Login("ungvien2");
        const string company = "recruiter/company";
        var dto = new { name = "Demo", taxCode = "MST-0004", address = "Huế" };
        await Error(await client.GetAsync(company), HttpStatusCode.Forbidden, "ROLE_REQUIRED");
        await Error(await client.PostAsJsonAsync("candidate/company", dto with { taxCode = "MST-0001" }),
            HttpStatusCode.Conflict, "TAX_CODE_ALREADY_USED");
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("candidate/company", dto)).StatusCode);
        await Error(await client.PostAsJsonAsync("candidate/company", dto), HttpStatusCode.Conflict, "COMPANY_ALREADY_EXISTS");
        await Error(await client.GetAsync(company), HttpStatusCode.Forbidden, "ROLE_REQUIRED");
        await UseSession(client, await client.PostAsync("auth/refresh", null));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(company)).StatusCode);
        await Error(await client.PutAsJsonAsync(company, dto), HttpStatusCode.Conflict, "INVALID_STATUS");
        var row = await db.Companies.SingleAsync(c => c.TaxCode == dto.taxCode);
        row.Status = VerificationStatus.REJECTED;
        row.RejectReason = "Thử lại";
        await db.SaveChangesAsync();
        var resubmits = await Task.WhenAll(client.PutAsJsonAsync(company, dto), client.PutAsJsonAsync(company, dto));
        Assert.Single(resubmits, r => r.StatusCode == HttpStatusCode.OK);
        await Error(Assert.Single(resubmits, r => !r.IsSuccessStatusCode), HttpStatusCode.Conflict, "INVALID_STATUS");
        await db.Entry(row).ReloadAsync();
        Assert.Equal(VerificationStatus.PENDING, row.Status);
        Assert.Null(row.RejectReason);
        await db.Accounts.Where(a => a.AccountId == row.OwnerAccountId)
            .ExecuteUpdateAsync(update => update.SetProperty(a => a.LockedAt, DateTimeOffset.UtcNow));
        await Error(await client.GetAsync(company), HttpStatusCode.Forbidden, "ACCOUNT_LOCKED");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("auth/logout", null)).StatusCode);
        await Error(await client.PostAsync("auth/refresh", null), HttpStatusCode.Unauthorized, "SESSION_EXPIRED");
    }

    [PostgresFact]
    public async Task Identity_verification_keeps_real_numbers_out_and_allows_one_open_request()
    {
        const string url = "candidate/identity-verification";
        const string realNumber = "001234567890";
        using var admin = await Login("admin");
        await Error(await admin.GetAsync(url), HttpStatusCode.Forbidden, "ROLE_REQUIRED");
        using var candidate = await Login("ungvien2");
        Assert.Equal("""{"status":"NOT_SUBMITTED","documentNumber":null,"rejectReason":null,"submittedAt":null}""",
            (await Value(await candidate.GetAsync(url))).GetRawText());

        // ST-04-02: số thật không vào database, cũng không vào log dù bật log chi tiết nhất.
        var lines = new ApiStartupTests.LogLines();
        await using (var verbose = factory.WithWebHostBuilder(host => host
            .UseSetting("Logging:LogLevel:Default", "Trace")
            .UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Trace")
            .ConfigureLogging(logging => logging.AddProvider(lines))))
        {
            using var client = verbose.CreateClient(new() { BaseAddress = candidate.BaseAddress! });
            client.DefaultRequestHeaders.Authorization = candidate.DefaultRequestHeaders.Authorization;
            await Error(await client.PostAsJsonAsync(url, new { documentNumber = realNumber }),
                HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        }
        Assert.Contains(lines, line => line.Contains("with arguments"));
        Assert.DoesNotContain(lines, line => line.Contains(realNumber));
        var accountId = await db.Accounts.Where(a => a.Email == "ungvien2@example.com").Select(a => a.AccountId).SingleAsync();
        Assert.False(await db.IdentityVerifications.AnyAsync(v => v.AccountId == accountId));

        // Bấm gửi hai lần: yêu cầu đầu chưa lưu xong nên yêu cầu sau qua được bước kiểm tra, unique index phải chặn nó.
        await using var tx = await db.Database.BeginTransactionAsync();
        var first = new IdentityVerification
        {
            IdentityVerificationId = Guid.NewGuid(), AccountId = accountId, DocumentNumber = "TEST-000001",
            Status = VerificationStatus.PENDING, SubmittedAt = DateTimeOffset.UtcNow
        };
        db.IdentityVerifications.Add(first);
        await db.SaveChangesAsync();
        var second = candidate.PostAsJsonAsync(url, new { documentNumber = "TEST-000002" });
        await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(1)));
        await tx.CommitAsync();
        await Error(await second, HttpStatusCode.Conflict, "INVALID_STATUS");

        // ST-04-01, gửi lại sau khi bị từ chối.
        first.Status = VerificationStatus.REJECTED;
        first.RejectReason = "Gửi lại";
        await db.SaveChangesAsync();
        var sent = await candidate.PostAsJsonAsync(url, new { documentNumber = " TEST-000003 " });
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        var pending = await Value(sent);
        Assert.Equal("PENDING", pending.GetProperty("status").GetString());
        Assert.Equal("TEST-000003", pending.GetProperty("documentNumber").GetString());
        Assert.Equal(JsonValueKind.Null, pending.GetProperty("rejectReason").ValueKind);
        Assert.Equal(pending.GetRawText(), (await Value(await candidate.GetAsync(url))).GetRawText());
    }

    [PostgresFact]
    public async Task Admin_opens_an_identity_with_a_trace_and_rejects_it_with_a_reason()
    {
        const string url = "candidate/identity-verification";
        const string list = "admin/identity-verifications";
        using var admin = await Login("admin");
        using var first = await Login("tuyendung2");
        using var candidate = await Login("ungvien2");
        await Value(await first.PostAsJsonAsync(url, new { documentNumber = "TEST-000001" }));
        await Value(await candidate.PostAsJsonAsync(url, new { documentNumber = "TEST-000002" }));

        // Gửi trước đứng trước, không có số giấy tờ. Xem danh sách thì chưa ghi nhật ký.
        var items = (await Value(await admin.GetAsync(list))).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["tuyendung2@example.com", "ungvien2@example.com"], items.Select(i => i.GetProperty("email").GetString()));
        Assert.Equal(["identityVerificationId", "fullName", "email", "status", "submittedAt"], items[1].EnumerateObject().Select(p => p.Name));
        Assert.False(await db.AccessLogs.AnyAsync());

        var id = items[1].GetProperty("identityVerificationId").GetGuid();
        var path = $"{list}/{id}";
        Assert.Equal("TEST-000002", (await Value(await admin.GetAsync(path))).GetProperty("documentNumber").GetString());
        var log = await db.AccessLogs.Include(l => l.Account).SingleAsync();
        Assert.Equal(("admin@example.com", AccessLogResourceType.IDENTITY_VERIFICATION, id), (log.Account.Email, log.ResourceType, log.ResourceId));

        // ST-26-03, ST-26-02.
        await Error(await candidate.GetAsync(list), HttpStatusCode.Forbidden, "ROLE_REQUIRED");
        await Error(await candidate.PostAsync($"{path}/approve", null), HttpStatusCode.Forbidden, "ROLE_REQUIRED");
        await Error(await admin.PostAsJsonAsync($"{path}/reject", new { reason = " " }), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        await Value(await admin.PostAsJsonAsync($"{path}/reject", new { reason = "Thiếu thông tin" }));
        Assert.Equal("Thiếu thông tin", (await Value(await candidate.GetAsync(url))).GetProperty("rejectReason").GetString());
        await Value(await candidate.PostAsJsonAsync(url, new { documentNumber = "TEST-000003" }));
        await Error(await admin.GetAsync($"{list}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "IDENTITY_VERIFICATION_NOT_FOUND");
    }

    [PostgresFact]
    public async Task Admin_approves_the_oldest_company_and_its_owner_sees_it_right_away()
    {
        const string list = "admin/companies";
        using var admin = await Login("admin");
        using var owner = await Login("tuyendung3");
        using var newOwner = await Login("ungvien2");
        await Value(await newOwner.PostAsJsonAsync("candidate/company", new { name = "Demo", taxCode = "MST-0004", address = "Huế" }));
        var items = (await Value(await admin.GetAsync(list))).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["MST-0003", "MST-0004"], items.Select(i => i.GetProperty("taxCode").GetString()));
        Assert.Equal(["companyId", "name", "taxCode", "status", "submittedAt"], items[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal(2, (await Value(await admin.GetAsync($"{list}?status=APPROVED"))).GetProperty("totalItems").GetInt32());

        var path = $"{list}/{items[0].GetProperty("companyId").GetGuid()}";
        var detail = await Value(await admin.GetAsync(path));
        Assert.Equal(("MST-0003", "Vũ Thị G", "tuyendung3@example.com"), (detail.GetProperty("taxCode").GetString(),
            detail.GetProperty("ownerName").GetString(), detail.GetProperty("ownerEmail").GetString()));

        await Error(await owner.GetAsync(list), HttpStatusCode.Forbidden, "ROLE_REQUIRED");
        await Error(await owner.PostAsync($"{path}/approve", null), HttpStatusCode.Forbidden, "ROLE_REQUIRED");
        await Value(await admin.PostAsync($"{path}/approve", null));
        Assert.Equal("APPROVED", (await Value(await owner.GetAsync("recruiter/company"))).GetProperty("status").GetString());
        await Error(await admin.PostAsync($"{list}/{Guid.NewGuid()}/approve", null), HttpStatusCode.NotFound, "COMPANY_NOT_FOUND");
    }

    [PostgresFact]
    public async Task An_admin_who_reviews_second_is_told_the_request_is_done()
    {
        using var admin = await Login("admin");
        var company = await db.Companies.SingleAsync(c => c.Status == VerificationStatus.PENDING);
        var identity = new IdentityVerification
        {
            IdentityVerificationId = Guid.NewGuid(), AccountId = company.OwnerAccountId, DocumentNumber = "TEST-000001",
            Status = VerificationStatus.PENDING, SubmittedAt = DateTimeOffset.UtcNow
        };
        db.IdentityVerifications.Add(identity);
        await db.SaveChangesAsync();

        // Admin kia từ chối nhưng chưa lưu xong, nên hai yêu cầu duyệt phải chờ rồi đọc lại trạng thái.
        await using var tx = await db.Database.BeginTransactionAsync();
        company.Status = identity.Status = VerificationStatus.REJECTED;
        await db.SaveChangesAsync();
        var approvals = new[] { $"companies/{company.CompanyId}", $"identity-verifications/{identity.IdentityVerificationId}" }
            .Select(path => admin.PostAsync($"admin/{path}/approve", null)).ToList();
        await Task.WhenAny(Task.WhenAll(approvals), Task.Delay(TimeSpan.FromSeconds(1)));
        await tx.CommitAsync();

        foreach (var approval in approvals) await Error(await approval, HttpStatusCode.Conflict, "INVALID_STATUS");
        Assert.False(await db.Notifications.AnyAsync());
    }

    [PostgresFact]
    public async Task Missing_or_expired_token_does_not_start_a_session()
    {
        using var client = Client();
        await Error(await client.GetAsync("recruiter/jobs"), HttpStatusCode.Unauthorized, "SESSION_EXPIRED");
        var id = await db.Accounts.Where(a => a.Email == "tuyendung2@example.com").Select(a => a.AccountId).SingleAsync();
        var token = new JwtSecurityToken("FWork", "FWork.Client", [new("sub", id.ToString())],
            expires: DateTime.UtcNow.AddMinutes(-1),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        await Error(await client.GetAsync("recruiter/jobs"), HttpStatusCode.Unauthorized, "SESSION_EXPIRED");
    }

    [PostgresFact]
    public async Task Jobs_are_filtered_by_visibility_owner_and_status_and_can_be_moderated()
    {
        using var recruiter = await Login("tuyendung2");
        using var admin = await Login("admin");
        using var pending = await Login("tuyendung3");
        var first = await Value(await recruiter.GetAsync("jobs?skill=reaCT&employmentType=INTERNSHIP&minSalary=100000000"));
        Assert.EndsWith("(B2)", Assert.Single(first.GetProperty("items").EnumerateArray()).GetProperty("title").GetString());
        Assert.Equal(3, (await Value(await recruiter.GetAsync("jobs"))).GetProperty("totalItems").GetInt32());
        var draft = new { title = "Lập trình viên" };
        var pendingId = (await Value(await pending.PostAsJsonAsync("recruiter/jobs", draft))).GetProperty("jobId").GetGuid();
        await Error(await pending.PostAsync($"recruiter/jobs/{pendingId}/submit", null),
            HttpStatusCode.UnprocessableEntity, "COMPANY_NOT_VERIFIED");
        var id = (await Value(await recruiter.PostAsJsonAsync("recruiter/jobs", draft))).GetProperty("jobId").GetGuid();
        var path = $"recruiter/jobs/{id}";
        await Error(await pending.GetAsync(path), HttpStatusCode.NotFound, "JOB_NOT_FOUND");
        await Error(await admin.GetAsync($"admin/jobs/{id}"), HttpStatusCode.NotFound, "JOB_NOT_FOUND");
        await Error(await recruiter.PostAsync($"{path}/submit", null), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var data = new
        {
            draft.title, description = "Backend", skills = new[] { "C#" }, workSchedule = "Mon-Fri",
            employmentType = "FULL_TIME", workMode = "REMOTE", isSalaryNegotiable = true,
            requirements = new[] { new { content = "LINQ", isRequired = true } },
            deadline = DateTimeOffset.UtcNow.AddDays(1)
        };
        await Value(await recruiter.PutAsJsonAsync(path, data));
        await Value(await recruiter.PostAsync($"{path}/submit", null));
        await Error(await recruiter.GetAsync($"jobs/{id}"), HttpStatusCode.NotFound, "JOB_NOT_FOUND");
        var reject = $"admin/jobs/{id}/reject";
        await Error(await admin.PostAsJsonAsync(reject, new { reason = " " }), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        await Value(await admin.PostAsJsonAsync(reject, new { reason = "Thiếu thông tin" }));
        await Value(await recruiter.PutAsJsonAsync(path, data));
        await Value(await recruiter.PostAsync($"{path}/submit", null));
        await Value(await admin.PostAsync($"admin/jobs/{id}/approve", null));
        Assert.Equal(2, await db.Notifications.CountAsync(n => n.JobId == id));
        await Value(await recruiter.GetAsync($"jobs/{id}"));
        await Error(await recruiter.PutAsJsonAsync(path, draft), HttpStatusCode.Conflict, "INVALID_STATUS");
        var copy = await Value(await recruiter.PostAsync($"{path}/copy", null));
        Assert.Equal("DRAFT", copy.GetProperty("status").GetString());
        Assert.Single(copy.GetProperty("requirements").EnumerateArray());
        await Value(await recruiter.PostAsync($"{path}/close", null));
        await Error(await recruiter.GetAsync($"jobs/{id}"), HttpStatusCode.NotFound, "JOB_NOT_FOUND");
    }

    [PostgresFact]
    public async Task Screening_interviews_and_overdue_offer_have_one_winner_under_concurrency()
    {
        using var recruiter = await Login("tuyendung2");
        using var candidate = await Login("ungvien1");
        var now = DateTimeOffset.UtcNow;
        var cv = await db.Cvs.SingleAsync(c => c.Account.Email == "ungvien1@example.com");
        var jobId = await db.Jobs.Where(j => j.Title.EndsWith("(B1)")).Select(j => j.JobId).SingleAsync();
        var id = Guid.NewGuid();
        db.Applications.Add(new FWork.Repository.Entities.Application
        {
            ApplicationId = id, JobId = jobId, CandidateAccountId = cv.AccountId, CvId = cv.CvId,
            Status = ApplicationStatus.SUBMITTED, SubmittedAt = now, StatusChangedAt = now
        });
        await db.SaveChangesAsync();

        var path = $"recruiter/applications/{id}";
        var own = $"candidate/applications/{id}";
        await Value(await recruiter.PostAsync($"{path}/start-screening", null));
        await Value(await recruiter.PutAsJsonAsync($"{path}/note", new { note = "Private" }));
        var invite = new { startsAt = now.AddDays(1), mode = "ONLINE", location = "https://example.com" };
        var result = await Value(await recruiter.PostAsJsonAsync($"{path}/interviews", invite));
        var meeting = result.GetProperty("interviews")[0].GetProperty("interviewId").GetGuid();
        await Error(await recruiter.PostAsJsonAsync($"{path}/interviews", invite), HttpStatusCode.Conflict, "INVALID_STATUS");
        await Value(await candidate.PostAsync($"candidate/interviews/{meeting}/confirm", null));
        var reason = new { reason = "Đổi lịch" };
        await Value(await candidate.PostAsJsonAsync($"candidate/interviews/{meeting}/request-reschedule", reason));
        await Value(await recruiter.PutAsJsonAsync($"recruiter/interviews/{meeting}", invite with { startsAt = now.AddDays(2) }));
        await Value(await recruiter.PutAsJsonAsync($"recruiter/interviews/{meeting}/feedback", new { feedback = "OK" }));
        var offer = await recruiter.PostAsJsonAsync($"{path}/offer", new
        {
            salary = 5000000, startDate = DateOnly.FromDateTime(now.AddDays(5).Date), respondBy = now.AddDays(3)
        });
        Assert.Equal(HttpStatusCode.Created, offer.StatusCode);
        Assert.Equal(InterviewStatus.CANCELLED, (await db.Interviews.SingleAsync()).Status);
        await db.Offers.ExecuteUpdateAsync(update => update.SetProperty(o => o.RespondBy, now.AddDays(-1)));
        async Task Maintain()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IApplicationService>().RunMaintenanceAsync(default);
        }
        await Task.WhenAll(Maintain(), Maintain());
        await Maintain();
        Assert.Equal(2, await db.Notifications.CountAsync(n => n.Type == NotificationType.OFFER_OVERDUE));
        Assert.Equal(ApplicationStatus.OFFERED, await db.Applications.Select(a => a.Status).SingleAsync());
        var replies = await Task.WhenAll(candidate.PostAsync($"{own}/offer/accept", null),
            recruiter.PostAsJsonAsync($"{path}/offer/withdraw", reason));
        Assert.Single(replies, r => r.IsSuccessStatusCode);
        await Error(Assert.Single(replies, r => !r.IsSuccessStatusCode), HttpStatusCode.Conflict, "INVALID_STATUS");
        Assert.Equal(1, await db.ApplicationStatusHistories.CountAsync(h => h.FromStatus == ApplicationStatus.OFFERED));
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.Type == NotificationType.OFFER_ACCEPTED ||
            n.Type == NotificationType.OFFER_WITHDRAWN));
    }

    [PostgresFact]
    public async Task A_concurrent_withdrawal_and_rejection_only_commit_one_change()
    {
        using var recruiter = await Login("tuyendung2");
        using var candidate = await Login("ungvien3");
        var id = await AddApplication("ungvien3", ApplicationStatus.SCREENING);
        var path = $"recruiter/applications/{id}";
        await Error(await recruiter.PostAsJsonAsync($"{path}/reject", new { reason = "" }),
            HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        var actions = await Task.WhenAll(candidate.PostAsync($"candidate/applications/{id}/withdraw", null),
            recruiter.PostAsJsonAsync($"{path}/reject", new { reason = "Không phù hợp" }));
        Assert.Single(actions, r => r.IsSuccessStatusCode);
        await Error(Assert.Single(actions, r => !r.IsSuccessStatusCode), HttpStatusCode.Conflict, "INVALID_STATUS");
        Assert.Equal(1, await db.ApplicationStatusHistories.CountAsync(h => h.ApplicationId == id));
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.ApplicationId == id));
        await Value(await recruiter.PutAsJsonAsync($"{path}/note", new { note = "Closed" }));
    }

    [PostgresFact]
    public async Task Simultaneous_wrong_passwords_are_all_counted_and_lock_the_login()
    {
        using var client = Client();
        Task<HttpResponseMessage> TryLogin(string value)
            => client.PostAsJsonAsync("auth/login", new { email = "ungvien1@example.com", password = value });
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => TryLogin("wrong-password")));
        await Error(await TryLogin(password), HttpStatusCode.TooManyRequests, "LOGIN_LOCKED");
    }

    [PostgresFact]
    public async Task Simultaneous_logouts_and_first_profile_saves_all_succeed()
    {
        using var client = await Login("ungvien2");
        await db.CandidateProfiles.Where(p => p.Account.Email == "ungvien2@example.com").ExecuteDeleteAsync();
        var saves = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => client.PutAsJsonAsync("candidate/profile", new { fullName = "Trần Thị B" })));
        Assert.All(saves, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var logouts = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => client.PostAsync("auth/logout", null)));
        Assert.All(logouts, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    [PostgresFact]
    public async Task Submit_names_the_empty_requirement_line_by_its_position()
    {
        using var recruiter = await Login("tuyendung2");
        // EF sắp theo khóa chính khi thiếu OrderBy, nên khóa ở đây ngược với thứ tự dòng.
        var job = new FWork.Repository.Entities.Job
        {
            JobId = Guid.NewGuid(), Title = "Tin nháp", CreatedAt = DateTimeOffset.UtcNow,
            CompanyId = await db.Companies.Where(c => c.TaxCode == "MST-0002").Select(c => c.CompanyId).SingleAsync(),
            Requirements =
            [
                new() { JobRequirementId = Guid.Parse("ffffffff-0000-0000-0000-000000000000"), Content = "LINQ", SortOrder = 0 },
                new() { JobRequirementId = Guid.Parse("00000000-0000-0000-0000-000000000001"), Content = "", SortOrder = 1 }
            ]
        };
        db.Jobs.Add(job);
        await db.SaveChangesAsync();
        var response = await recruiter.PostAsync($"recruiter/jobs/{job.JobId}/submit", null);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray();
        Assert.Equal("requirements[1].content", Assert.Single(errors.Select(e => e.GetProperty("field").GetString()),
            field => field!.StartsWith("requirements[")));
    }

    [PostgresFact]
    public async Task Nul_characters_are_reported_as_bad_input()
    {
        using var recruiter = await Login("tuyendung2");
        await Error(await recruiter.GetAsync("jobs?keyword=%00"), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        await Error(await recruiter.PostAsJsonAsync("recruiter/jobs", new { title = "a\0b" }),
            HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [PostgresFact]
    public async Task A_cv_used_by_an_application_cannot_be_deleted()
    {
        await AddApplication("ungvien1", ApplicationStatus.SUBMITTED);
        var cv = await db.Cvs.SingleAsync(c => c.Account.Email == "ungvien1@example.com");

        await Assert.ThrowsAsync<PostgresException>(() => db.Cvs.Where(c => c.CvId == cv.CvId).ExecuteDeleteAsync());
        // Hồ sơ đang được theo dõi trong cùng db, nên EF cũng không được tự gỡ cv_id để xóa cho được.
        db.Cvs.Remove(cv);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task History_follows_the_order_in_which_changes_were_saved()
    {
        var id = await AddApplication("ungvien3", ApplicationStatus.SUBMITTED);

        // Giữ khóa dòng để yêu cầu rút hồ sơ phải chờ, rồi lưu bước sàng lọc trước nó.
        await using var tx = await db.Database.BeginTransactionAsync();
        var application = (await db.LockApplicationAsync(id, default))!;
        await using var scope = factory.Services.CreateAsyncScope();
        var withdraw = scope.ServiceProvider.GetRequiredService<IApplicationService>()
            .WithdrawAsync(application.CandidateAccountId, id, new(), default);
        await Task.WhenAny(withdraw, Task.Delay(TimeSpan.FromSeconds(1)));
        Assert.False(withdraw.IsCompleted, "Yêu cầu rút hồ sơ phải chờ khóa dòng.");
        application.Status = ApplicationStatus.SCREENING;
        db.ApplicationStatusHistories.Add(new ApplicationStatusHistory
        {
            ApplicationId = id, FromStatus = ApplicationStatus.SUBMITTED, ToStatus = ApplicationStatus.SCREENING,
            ChangedByAccountId = application.Job.Company.OwnerAccountId, ChangedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        Assert.Equal([ApplicationStatus.SCREENING, ApplicationStatus.WITHDRAWN], (await withdraw).History.Select(h => h.Status));
    }
}
