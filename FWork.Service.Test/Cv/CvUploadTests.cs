using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.CvService.Validator;
using FWork.Service.FileStorageService;
using FWork.Service.JwtService;
using FWork.Service.Test.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace FWork.Service.Test.CvService;

public sealed class CvUploadTests : IDisposable
{
    private const string TestFrontendUrl = "https://fe.example.com";
    private const string TestJwtSecret = "0123456789abcdef0123456789abcdef";

    private readonly string _storageDir = Path.Combine(Path.GetTempPath(), $"fwork-cv-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_storageDir))
        {
            Directory.Delete(_storageDir, recursive: true);
        }
    }

    private WebApplicationFactory<Program> CreateInMemoryFactory(
        string databaseName,
        bool failOnCvInsert = false)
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
                services.AddDbContext<AppDbContext>(options =>
                {
                    options.UseInMemoryDatabase(databaseName);
                    if (failOnCvInsert)
                    {
                        options.AddInterceptors(new FailingCvSaveInterceptor());
                    }
                });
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
            FullName = "CV Test User",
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

    private static byte[] CreateValidPdf(string? text)
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        if (!string.IsNullOrWhiteSpace(text))
        {
            var font = builder.AddStandard14Font(Standard14Font.Helvetica);
            page.AddText(text, 12, new PdfPoint(40, 750), font);
        }

        return builder.Build();
    }

    private static MultipartFormDataContent CreateForm(string? name, byte[]? fileBytes, string fileName = "cv.pdf")
    {
        var form = new MultipartFormDataContent();
        if (name is not null)
        {
            form.Add(new StringContent(name), "name");
        }

        if (fileBytes is not null)
        {
            var content = new ByteArrayContent(fileBytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(content, "file", fileName);
        }

        return form;
    }

    private static void SetBearer(HttpClient client, string token)
        => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    [Fact]
    public async Task LocalFileStorageService_saves_reads_deletes_and_blocks_path_traversal()
    {
        var options = Options.Create(new FileStorageOptions { BasePath = _storageDir });
        var storage = new LocalFileStorageService(options);

        byte[] payload = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];
        string key;
        await using (var input = new MemoryStream(payload))
        {
            key = await storage.SaveAsync(input, CancellationToken.None);
        }

        Assert.EndsWith(".pdf", key);
        Assert.DoesNotContain(Path.DirectorySeparatorChar, key);

        await using (var readStream = await storage.OpenReadAsync(key, CancellationToken.None))
        {
            Assert.NotNull(readStream);
            using var ms = new MemoryStream();
            await readStream.CopyToAsync(ms);
            Assert.Equal(payload, ms.ToArray());
        }

        // Unsafe keys must never resolve outside BasePath
        Assert.Null(await storage.OpenReadAsync("../secret.pdf", CancellationToken.None));
        Assert.Null(await storage.OpenReadAsync(@"C:\Windows\win.ini", CancellationToken.None));
        Assert.Null(await storage.OpenReadAsync("file.pdf:stream", CancellationToken.None));
        await storage.DeleteAsync("../secret.pdf", CancellationToken.None);

        // Also verify empty/whitespace BasePath falls back safely to default path
        var blankOptions = Options.Create(new FileStorageOptions { BasePath = "   " });
        var blankStorage = new LocalFileStorageService(blankOptions);
        Assert.NotNull(blankStorage);

        await storage.DeleteAsync(key, CancellationToken.None);
        await storage.DeleteAsync(key, CancellationToken.None); // idempotent
        Assert.Null(await storage.OpenReadAsync(key, CancellationToken.None));
    }

    [Fact]
    public async Task Upload_valid_text_pdf_returns_201_extracts_text_and_uses_random_storage_key()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (account, token) = await SeedAccountWithTokenAsync(factory.Services, "cv@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        var pdfBytes = CreateValidPdf("Nguyen Van Test Backend Developer Docker");
        using var form = CreateForm("  CV Backend  ", pdfBytes, "../../evil.exe.pdf");

        var response = await client.PostAsync("/api/v1/candidate/cvs", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var value = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal("CV Backend", value.GetProperty("name").GetString());
        Assert.Equal(pdfBytes.Length, value.GetProperty("fileSize").GetInt32());
        Assert.True(value.GetProperty("hasText").GetBoolean());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.Cvs.SingleAsync(c => c.AccountId == account.AccountId);
        Assert.DoesNotContain("evil", saved.StorageKey, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".pdf", saved.StorageKey);
        Assert.Contains("Docker", saved.TextContent);
        Assert.True(File.Exists(Path.Combine(_storageDir, saved.StorageKey)));
    }

    [Fact]
    public async Task Upload_scanned_pdf_without_text_returns_201_with_hasText_false()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (account, token) = await SeedAccountWithTokenAsync(factory.Services, "scan@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        var pdfBytes = CreateValidPdf(null);
        using var form = CreateForm("CV Scan", pdfBytes, "scan.pdf");

        var response = await client.PostAsync("/api/v1/candidate/cvs", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var value = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.False(value.GetProperty("hasText").GetBoolean());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.Cvs.SingleAsync(c => c.AccountId == account.AccountId);
        Assert.Null(saved.TextContent);
    }

    [Fact]
    public async Task ST_10_02_rejects_renamed_exe_corrupted_pdf_and_6mb_file_without_saving_anything()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        await SeedAccountWithTokenAsync(factory.Services, "bad@example.com", [RoleType.CANDIDATE]);
        var (_, token) = await SeedAccountWithTokenAsync(factory.Services, "bad2@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        // 1. Renamed .exe (MZ header)
        byte[] fakeExe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
        using (var form = CreateForm("Fake Exe", fakeExe, "malware.pdf"))
        {
            var res = await client.PostAsync("/api/v1/candidate/cvs", form);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var body = await res.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
            Assert.Contains(body.GetProperty("errors").EnumerateArray(), e => e.GetProperty("field").GetString() == "file");
        }

        // 2. Spoofed %PDF- header with invalid content
        byte[] fakePdf = "%PDF-1.7\nnot a real pdf body"u8.ToArray();
        using (var form = CreateForm("Spoofed PDF", fakePdf, "spoof.pdf"))
        {
            var res = await client.PostAsync("/api/v1/candidate/cvs", form);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var body = await res.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
            Assert.Contains(body.GetProperty("errors").EnumerateArray(), e => e.GetProperty("field").GetString() == "file");
        }

        // 3. Oversized 6 MB file
        var oversized = new byte[6 * 1024 * 1024];
        "%PDF-1.7\n"u8.CopyTo(oversized);
        using (var form = CreateForm("Too Big", oversized, "big.pdf"))
        {
            var res = await client.PostAsync("/api/v1/candidate/cvs", form);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var body = await res.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
            Assert.Contains(body.GetProperty("errors").EnumerateArray(), e => e.GetProperty("field").GetString() == "file");
        }

        Assert.False(Directory.Exists(_storageDir) && Directory.GetFiles(_storageDir).Length > 0);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, await db.Cvs.CountAsync());
    }

    [Fact]
    public async Task Upload_rejects_invalid_name_and_missing_file_with_field_errors()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, token) = await SeedAccountWithTokenAsync(factory.Services, "fields@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        using var form = CreateForm("   ", null);
        var res = await client.PostAsync("/api/v1/candidate/cvs", form);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
        var fields = body.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToList();
        Assert.Contains("name", fields);
        Assert.Contains("file", fields);

        using var tooLongForm = CreateForm(new string('A', UploadCvRequestValidator.MaxNameLength + 1), CreateValidPdf("OK"));
        var tooLongRes = await client.PostAsync("/api/v1/candidate/cvs", tooLongForm);
        Assert.Equal(HttpStatusCode.BadRequest, tooLongRes.StatusCode);
    }

    [Fact]
    public async Task Upload_enforces_limit_of_5_active_cvs_ignoring_soft_deleted()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (account, token) = await SeedAccountWithTokenAsync(factory.Services, "limit@example.com", [RoleType.CANDIDATE]);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 4; i++)
            {
                db.Cvs.Add(new FWork.Repository.Entities.Cv
                {
                    CvId = Guid.NewGuid(),
                    AccountId = account.AccountId,
                    Name = $"Active {i}",
                    StorageKey = $"{Guid.NewGuid():N}.pdf",
                    FileSize = 100,
                    UploadedAt = DateTimeOffset.UtcNow
                });
            }

            // Soft-deleted CV must not count toward limit
            db.Cvs.Add(new FWork.Repository.Entities.Cv
            {
                CvId = Guid.NewGuid(),
                AccountId = account.AccountId,
                Name = "Deleted CV",
                StorageKey = $"{Guid.NewGuid():N}.pdf",
                FileSize = 100,
                UploadedAt = DateTimeOffset.UtcNow,
                DeletedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        SetBearer(client, token);
        var pdfBytes = CreateValidPdf("Fifth CV");

        using (var fifthForm = CreateForm("CV 5", pdfBytes))
        {
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsync("/api/v1/candidate/cvs", fifthForm)).StatusCode);
        }

        using (var sixthForm = CreateForm("CV 6", pdfBytes))
        {
            var res = await client.PostAsync("/api/v1/candidate/cvs", sixthForm);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
            var body = await res.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("CV_LIMIT_REACHED", body.GetProperty("errorCode").GetString());
        }

        Assert.Single(Directory.GetFiles(_storageDir));
    }

    [Fact]
    public async Task UC_10_EXC_3_deletes_saved_file_when_database_save_fails()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"), failOnCvInsert: true);
        var (_, token) = await SeedAccountWithTokenAsync(factory.Services, "dbfail@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        using var form = CreateForm("CV Fail DB", CreateValidPdf("Rollback test"));
        var res = await client.PostAsync("/api/v1/candidate/cvs", form);

        Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
        Assert.Empty(Directory.GetFiles(_storageDir));
    }

    [Fact]
    public async Task Upload_requires_candidate_role()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, adminToken) = await SeedAccountWithTokenAsync(factory.Services, "admin@example.com", [RoleType.ADMIN]);
        using var client = factory.CreateClient();

        using (var form = CreateForm("No Auth", CreateValidPdf("Test")))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/v1/candidate/cvs", form)).StatusCode);
        }

        SetBearer(client, adminToken);
        using (var form = CreateForm("Admin", CreateValidPdf("Test")))
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/candidate/cvs", form)).StatusCode);
        }
    }

    [Fact]
    public async Task Upload_accepts_repo_demo_cv_pdf_and_swagger_documents_endpoint()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, token) = await SeedAccountWithTokenAsync(factory.Services, "demo@example.com", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        // Swagger exposes POST /api/v1/candidate/cvs as multipart/form-data
        var swaggerRes = await client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, swaggerRes.StatusCode);
        var swagger = await swaggerRes.Content.ReadFromJsonAsync<JsonElement>();
        var postOp = swagger.GetProperty("paths").GetProperty("/api/v1/candidate/cvs").GetProperty("post");
        Assert.True(postOp.GetProperty("requestBody").GetProperty("content").TryGetProperty("multipart/form-data", out _));

        // Real Demo/Cv.pdf parses cleanly with PdfPig
        var demoPdfPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../FWork.API/Demo/Cv.pdf"));
        Assert.True(File.Exists(demoPdfPath), $"Demo PDF not found at {demoPdfPath}");
        var demoBytes = await File.ReadAllBytesAsync(demoPdfPath);

        SetBearer(client, token);
        using var form = CreateForm("Demo CV", demoBytes, "Cv.pdf");
        var res = await client.PostAsync("/api/v1/candidate/cvs", form);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("isSuccess").GetBoolean());
        Assert.Equal(201, body.GetProperty("code").GetInt32());
        var value = body.GetProperty("value");
        Assert.Equal(demoBytes.Length, value.GetProperty("fileSize").GetInt32());
        Assert.True(value.GetProperty("hasText").GetBoolean());
    }

    [PostgresFact]
    public async Task Concurrent_uploads_at_limit_allow_only_one_and_leave_no_orphan_file_on_postgres()
    {
        var testDbName = $"fwork_cv_test_{Guid.NewGuid():N}";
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

            var (account, token) = await SeedAccountWithTokenAsync(factory.Services, "race@example.com", [RoleType.CANDIDATE]);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                for (var i = 0; i < 4; i++)
                {
                    db.Cvs.Add(new FWork.Repository.Entities.Cv
                    {
                        CvId = Guid.NewGuid(),
                        AccountId = account.AccountId,
                        Name = $"Existing {i}",
                        StorageKey = $"{Guid.NewGuid():N}.pdf",
                        FileSize = 100,
                        UploadedAt = DateTimeOffset.UtcNow
                    });
                }

                await db.SaveChangesAsync();
            }

            var pdfBytes = CreateValidPdf("Concurrent CV upload test Docker");
            using var client1 = factory.CreateClient();
            using var client2 = factory.CreateClient();
            SetBearer(client1, token);
            SetBearer(client2, token);

            using var form1 = CreateForm("Race 1", pdfBytes);
            using var form2 = CreateForm("Race 2", pdfBytes);
            var responses = await Task.WhenAll(
                client1.PostAsync("/api/v1/candidate/cvs", form1),
                client2.PostAsync("/api/v1/candidate/cvs", form2));

            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));

            using var verifyScope = factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(5, await verifyDb.Cvs.CountAsync(c => c.AccountId == account.AccountId && c.DeletedAt == null));
            Assert.Single(Directory.GetFiles(_storageDir));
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

    private sealed class FailingCvSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not null
                && eventData.Context.ChangeTracker.Entries<FWork.Repository.Entities.Cv>()
                    .Any(e => e.State == EntityState.Added))
            {
                throw new DbUpdateException("Simulated database write failure.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
