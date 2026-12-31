using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.JwtService;
using FWork.Service.Test.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace FWork.Service.Test.CvService;

public sealed class CvLibraryTests : IDisposable
{
    private const string TestFrontendUrl = "https://fe.example.com";
    private const string TestJwtSecret = "0123456789abcdef0123456789abcdef";

    private readonly string _storageDir = Path.Combine(Path.GetTempPath(), $"fwork-cvlib-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_storageDir))
        {
            Directory.Delete(_storageDir, recursive: true);
        }
    }

    private WebApplicationFactory<Program> CreateInMemoryFactory(string databaseName)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("ConnectionStrings:Default", "Host=localhost")
            .UseSetting("FrontendUrl", TestFrontendUrl)
            .UseSetting("Seed:Enabled", "false")
            .UseSetting("Jwt:SecretKey", TestJwtSecret)
            .UseSetting("FileStorage:BasePath", _storageDir)
            .ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(databaseName));
            }));
    }

    private static async Task<(Account Account, string Token)> SeedAccountWithTokenAsync(
        IServiceProvider services,
        string email,
        RoleType[] roles)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtService>();

        var account = new Account
        {
            AccountId = Guid.NewGuid(),
            Email = email.ToLowerInvariant(),
            FullName = "CV Library User",
            PasswordHash = "hashed",
            FailedLoginCount = 0,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Accounts.Add(account);
        foreach (var role in roles)
        {
            db.AccountRoles.Add(new AccountRole { AccountId = account.AccountId, Role = role });
        }

        await db.SaveChangesAsync();
        return (account, jwt.GenerateAccessToken(account.AccountId, account.FullName, roles));
    }

    private static byte[] CreateValidPdf(string text)
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        page.AddText(text, 12, new PdfPoint(40, 750), font);
        return builder.Build();
    }

    private static void SetBearer(HttpClient client, string token)
        => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task<(Guid CvId, string StorageKey, byte[] PdfBytes)> UploadSampleCvAsync(
        HttpClient client,
        IServiceProvider services,
        string name,
        string pdfText = "Sample CV PDF content")
    {
        var pdfBytes = CreateValidPdf(pdfText);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(name), "name");
        var fileContent = new ByteArrayContent(pdfBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileContent, "file", "cv.pdf");

        var res = await client.PostAsync("/api/v1/candidate/cvs", form);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var value = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        var cvId = Guid.Parse(value.GetProperty("cvId").GetString()!);

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storageKey = (await db.Cvs.SingleAsync(c => c.CvId == cvId)).StorageKey;
        return (cvId, storageKey, pdfBytes);
    }

    [Fact]
    public async Task Get_list_returns_array_excluding_soft_deleted_and_other_users_cvs()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (owner, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "owner@example.com", [RoleType.CANDIDATE]);
        var (_, otherToken) = await SeedAccountWithTokenAsync(factory.Services, "other@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        SetBearer(client, otherToken);
        await UploadSampleCvAsync(client, factory.Services, "Other User CV");

        SetBearer(client, ownerToken);
        var (firstId, _, _) = await UploadSampleCvAsync(client, factory.Services, "First CV");
        var (secondId, _, _) = await UploadSampleCvAsync(client, factory.Services, "Second CV");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var first = await db.Cvs.SingleAsync(c => c.CvId == firstId && c.AccountId == owner.AccountId);
            first.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var res = await client.GetAsync("/api/v1/candidate/cvs");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var value = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal(JsonValueKind.Array, value.ValueKind);
        var item = Assert.Single(value.EnumerateArray());
        Assert.Equal(secondId.ToString(), item.GetProperty("cvId").GetString());
        Assert.Equal("Second CV", item.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Rename_updates_name_validates_input_and_returns_404_for_other_user_or_deleted()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "renowner@example.com", [RoleType.CANDIDATE]);
        var (_, otherToken) = await SeedAccountWithTokenAsync(factory.Services, "renother@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        SetBearer(client, ownerToken);
        var (cvId, _, _) = await UploadSampleCvAsync(client, factory.Services, "Old Name");

        // Invalid name -> 400 VALIDATION_FAILED on field name
        var invalidRes = await client.PutAsJsonAsync($"/api/v1/candidate/cvs/{cvId}", new { name = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);
        var invalidBody = await invalidRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_FAILED", invalidBody.GetProperty("errorCode").GetString());
        Assert.Contains(invalidBody.GetProperty("errors").EnumerateArray(), e => e.GetProperty("field").GetString() == "name");

        // Other user -> 404 CV_NOT_FOUND
        SetBearer(client, otherToken);
        var otherRes = await client.PutAsJsonAsync($"/api/v1/candidate/cvs/{cvId}", new { name = "Hacked" });
        Assert.Equal(HttpStatusCode.NotFound, otherRes.StatusCode);
        Assert.Equal("CV_NOT_FOUND", (await otherRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString());

        // Owner rename -> 200 with updated DTO
        SetBearer(client, ownerToken);
        var okRes = await client.PutAsJsonAsync($"/api/v1/candidate/cvs/{cvId}", new { name = "  New CV Name  " });
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var val = (await okRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal("New CV Name", val.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Delete_hard_deletes_unused_cv_and_file_and_returns_404_afterwards()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "delowner@example.com", [RoleType.CANDIDATE]);
        var (_, otherToken) = await SeedAccountWithTokenAsync(factory.Services, "delother@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        SetBearer(client, ownerToken);
        var (cvId, storageKey, _) = await UploadSampleCvAsync(client, factory.Services, "Unused CV");
        var filePath = Path.Combine(_storageDir, storageKey);
        Assert.True(File.Exists(filePath));

        // Other user cannot delete -> 404
        SetBearer(client, otherToken);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/v1/candidate/cvs/{cvId}")).StatusCode);
        Assert.True(File.Exists(filePath));

        // Owner hard-deletes unused CV
        SetBearer(client, ownerToken);
        var delRes = await client.DeleteAsync($"/api/v1/candidate/cvs/{cvId}");
        Assert.Equal(HttpStatusCode.OK, delRes.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await delRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value").ValueKind);

        Assert.False(File.Exists(filePath));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Null(await db.Cvs.FirstOrDefaultAsync(c => c.CvId == cvId));
        }

        // Second delete -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/v1/candidate/cvs/{cvId}")).StatusCode);
    }

    [Fact]
    public async Task UC_10_AC_3_delete_soft_deletes_cv_used_by_application_and_keeps_row_and_file()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (owner, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "usedcv@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        SetBearer(client, ownerToken);
        var (cvId, storageKey, _) = await UploadSampleCvAsync(client, factory.Services, "Submitted CV");
        var filePath = Path.Combine(_storageDir, storageKey);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Applications.Add(new FWork.Repository.Entities.Application
            {
                ApplicationId = Guid.NewGuid(),
                JobId = Guid.NewGuid(),
                CandidateAccountId = owner.AccountId,
                CvId = cvId,
                Status = ApplicationStatus.SUBMITTED,
                IsAiAllowed = false,
                AiConsentVersion = "v1",
                SubmittedAt = DateTimeOffset.UtcNow,
                StatusChangedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var delRes = await client.DeleteAsync($"/api/v1/candidate/cvs/{cvId}");
        Assert.Equal(HttpStatusCode.OK, delRes.StatusCode);

        // Hidden from library list
        var list = (await (await client.GetAsync("/api/v1/candidate/cvs")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Empty(list.EnumerateArray());

        // DB row & physical PDF remain intact for the application
        Assert.True(File.Exists(filePath));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var saved = await db.Cvs.SingleAsync(c => c.CvId == cvId);
            Assert.NotNull(saved.DeletedAt);
        }

        // Cannot rename or download deleted CV from candidate library
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/v1/candidate/cvs/{cvId}", new { name = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/candidate/cvs/{cvId}/file")).StatusCode);
    }

    [Fact]
    public async Task ST_10_01_and_ST_10_03_download_streams_raw_pdf_logs_access_and_blocks_others()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (owner, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "ungvien1@example.com", [RoleType.CANDIDATE]);
        var (_, otherToken) = await SeedAccountWithTokenAsync(factory.Services, "ungvien2@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        SetBearer(client, ownerToken);
        var (cvId, _, expectedBytes) = await UploadSampleCvAsync(client, factory.Services, "CV Frontend", "ST-10-01 PDF bytes");

        // Unauthenticated (incognito) -> 401
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/candidate/cvs/{cvId}/file")).StatusCode);

        // Other candidate (ungvien2) -> 404 CV_NOT_FOUND, NO AccessLog written
        SetBearer(client, otherToken);
        var otherRes = await client.GetAsync($"/api/v1/candidate/cvs/{cvId}/file");
        Assert.Equal(HttpStatusCode.NotFound, otherRes.StatusCode);
        Assert.Equal("CV_NOT_FOUND", (await otherRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(0, await db.AccessLogs.CountAsync());
        }

        // Owner downloads raw PDF (not JSON envelope) and writes AccessLog (BR-046)
        SetBearer(client, ownerToken);
        var okRes = await client.GetAsync($"/api/v1/candidate/cvs/{cvId}/file");
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        Assert.Equal("application/pdf", okRes.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", okRes.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(expectedBytes, await okRes.Content.ReadAsByteArrayAsync());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var log = await db.AccessLogs.SingleAsync();
            Assert.Equal(owner.AccountId, log.AccountId);
            Assert.Equal(AccessLogResourceType.CV, log.ResourceType);
            Assert.Equal(cvId, log.ResourceId);
        }
    }

    [PostgresFact]
    public async Task Cv_library_soft_delete_hard_delete_and_access_log_work_on_postgres()
    {
        var testDbName = $"fwork_cvlib_test_{Guid.NewGuid():N}";
        var testConnString = new NpgsqlConnectionStringBuilder(PostgresFactAttribute.ConnectionString!)
        {
            Database = testDbName
        }.ConnectionString;

        await using var cleanupDb = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(testConnString).Options);
        WebApplicationFactory<Program>? factory = null;

        try
        {
            await cleanupDb.Database.MigrateAsync();

            factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
                .UseSetting("ConnectionStrings:Default", testConnString)
                .UseSetting("FrontendUrl", TestFrontendUrl)
                .UseSetting("Seed:Enabled", "false")
                .UseSetting("Jwt:SecretKey", TestJwtSecret)
                .UseSetting("FileStorage:BasePath", _storageDir));

            var (owner, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "pgcv@example.com", [RoleType.CANDIDATE]);
            var (recruiter, _) = await SeedAccountWithTokenAsync(factory.Services, "pgrec@example.com", [RoleType.RECRUITER]);
            using var client = factory.CreateClient();
            SetBearer(client, ownerToken);

            var (unusedId, unusedKey, _) = await UploadSampleCvAsync(client, factory.Services, "Unused PG");
            var (usedId, usedKey, usedBytes) = await UploadSampleCvAsync(client, factory.Services, "Used PG");

            // Seed real FK chain (Company -> Job -> Application) referencing usedId
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var company = new Company
                {
                    CompanyId = Guid.NewGuid(),
                    OwnerAccountId = recruiter.AccountId,
                    Name = "PG Test Co",
                    TaxCode = "MST-CVLIB-01",
                    Address = "HCMC",
                    Status = VerificationStatus.APPROVED,
                    SubmittedAt = DateTimeOffset.UtcNow
                };
                var job = new FWork.Repository.Entities.Job
                {
                    JobId = Guid.NewGuid(),
                    CompanyId = company.CompanyId,
                    Title = "PG Job",
                    Description = "Desc",
                    WorkSchedule = "Mon-Fri",
                    EmploymentType = EmploymentType.FULL_TIME,
                    WorkMode = WorkMode.REMOTE,
                    IsSalaryNegotiable = true,
                    Deadline = DateTimeOffset.UtcNow.AddDays(30),
                    Status = JobStatus.PUBLISHED,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                db.Companies.Add(company);
                db.Jobs.Add(job);
                db.Applications.Add(new FWork.Repository.Entities.Application
                {
                    ApplicationId = Guid.NewGuid(),
                    JobId = job.JobId,
                    CandidateAccountId = owner.AccountId,
                    CvId = usedId,
                    Status = ApplicationStatus.SUBMITTED,
                    IsAiAllowed = false,
                    AiConsentVersion = "v1",
                    SubmittedAt = DateTimeOffset.UtcNow,
                    StatusChangedAt = DateTimeOffset.UtcNow
                });
                await db.SaveChangesAsync();
            }

            // Download logs AccessLog
            var dl = await client.GetAsync($"/api/v1/candidate/cvs/{usedId}/file");
            Assert.Equal(HttpStatusCode.OK, dl.StatusCode);
            Assert.Equal(usedBytes, await dl.Content.ReadAsByteArrayAsync());

            // Delete unused -> hard delete + file removed
            Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/v1/candidate/cvs/{unusedId}")).StatusCode);
            Assert.False(File.Exists(Path.Combine(_storageDir, unusedKey)));

            // Delete used -> soft delete + file preserved (RestrictCvDeletion FK safe)
            Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/v1/candidate/cvs/{usedId}")).StatusCode);
            Assert.True(File.Exists(Path.Combine(_storageDir, usedKey)));

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Null(await db.Cvs.FirstOrDefaultAsync(c => c.CvId == unusedId));
                Assert.NotNull((await db.Cvs.SingleAsync(c => c.CvId == usedId)).DeletedAt);
                Assert.Single(await db.AccessLogs.Where(l => l.ResourceId == usedId && l.ResourceType == AccessLogResourceType.CV).ToListAsync());
            }
        }
        finally
        {
            if (factory is not null)
            {
                await factory.DisposeAsync();
            }

            await cleanupDb.Database.EnsureDeletedAsync();
        }
    }
}
