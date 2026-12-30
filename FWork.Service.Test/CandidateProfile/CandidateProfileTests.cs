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

namespace FWork.Service.Test.CandidateProfile;

public sealed class CandidateProfileTests
{
    private const string TestFrontendUrl = "https://fe.example.com";
    private const string TestJwtSecret = "0123456789abcdef0123456789abcdef";

    private static WebApplicationFactory<Program> CreateInMemoryFactory(string databaseName)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("ConnectionStrings:Default", "Host=localhost")
            .UseSetting("FrontendUrl", TestFrontendUrl)
            .UseSetting("Seed:Enabled", "false")
            .UseSetting("Jwt:SecretKey", TestJwtSecret)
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
        string fullName,
        RoleType[] roles)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtService>();

        var account = new Account
        {
            AccountId = Guid.NewGuid(),
            Email = email.ToLowerInvariant(),
            FullName = fullName,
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

    private static void SetBearer(HttpClient client, string token)
        => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    [Fact]
    public async Task Get_empty_profile_returns_200_with_null_scalars_and_empty_lists_not_404()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, token) = await SeedAccountWithTokenAsync(
            factory.Services, "empty@example.com", "Empty Candidate", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        var response = await client.GetAsync("/api/v1/candidate/profile");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var value = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal("Empty Candidate", value.GetProperty("fullName").GetString());
        Assert.Equal("empty@example.com", value.GetProperty("email").GetString());
        Assert.Equal(JsonValueKind.Null, value.GetProperty("phone").ValueKind);
        Assert.Equal(JsonValueKind.Null, value.GetProperty("about").ValueKind);
        Assert.Empty(value.GetProperty("skills").EnumerateArray());
        Assert.Empty(value.GetProperty("educations").EnumerateArray());
        Assert.Empty(value.GetProperty("experiences").EnumerateArray());
        Assert.Empty(value.GetProperty("projects").EnumerateArray());
    }

    [Fact]
    public async Task ST_03_01_put_replaces_entire_profile_and_persists_across_get()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, token) = await SeedAccountWithTokenAsync(
            factory.Services, "cand@example.com", "Old Name", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        var payload = new
        {
            fullName = "  Nguyễn Văn A  ",
            phone = "0900000001",
            about = "  Sinh viên năm 3.  ",
            skills = new[] { " React ", "C#" },
            educations = new[]
            {
                new { school = "Đại học Ví Dụ", major = "SE", startDate = "2024-09-01", endDate = (string?)null }
            },
            experiences = new[]
            {
                new
                {
                    company = "Công ty Ví Dụ",
                    position = "Intern",
                    startDate = "2026-06-01",
                    endDate = "2026-08-31",
                    description = "Làm backend."
                }
            },
            projects = new[]
            {
                new { name = "F-Work", description = "Portal", link = "https://example.com/fwork" }
            }
        };

        var putRes = await client.PutAsJsonAsync("/api/v1/candidate/profile", payload);
        Assert.Equal(HttpStatusCode.OK, putRes.StatusCode);

        var getRes = await client.GetAsync("/api/v1/candidate/profile");
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        var value = (await getRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal("Nguyễn Văn A", value.GetProperty("fullName").GetString());
        Assert.Equal("0900000001", value.GetProperty("phone").GetString());
        Assert.Equal("Sinh viên năm 3.", value.GetProperty("about").GetString());
        Assert.Equal(["React", "C#"], value.GetProperty("skills").EnumerateArray().Select(s => s.GetString()!).ToArray());
        Assert.Equal("Đại học Ví Dụ", value.GetProperty("educations")[0].GetProperty("school").GetString());
        Assert.Equal(JsonValueKind.Null, value.GetProperty("educations")[0].GetProperty("endDate").ValueKind);
        Assert.Equal("Công ty Ví Dụ", value.GetProperty("experiences")[0].GetProperty("company").GetString());
        Assert.Equal("https://example.com/fwork", value.GetProperty("projects")[0].GetProperty("link").GetString());

        // Second PUT replaces previous lists completely
        var replaceRes = await client.PutAsJsonAsync("/api/v1/candidate/profile", new
        {
            fullName = "Nguyễn Văn A",
            phone = (string?)null,
            about = (string?)null,
            skills = Array.Empty<string>(),
            educations = Array.Empty<object>(),
            experiences = Array.Empty<object>(),
            projects = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.OK, replaceRes.StatusCode);
        var replaced = (await replaceRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Empty(replaced.GetProperty("skills").EnumerateArray());
        Assert.Empty(replaced.GetProperty("educations").EnumerateArray());
        Assert.Empty(replaced.GetProperty("experiences").EnumerateArray());
        Assert.Empty(replaced.GetProperty("projects").EnumerateArray());
    }

    [Fact]
    public async Task EndDate_before_startDate_reports_exact_camelCase_field_path()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, token) = await SeedAccountWithTokenAsync(
            factory.Services, "dates@example.com", "Date Test", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        var response = await client.PutAsJsonAsync("/api/v1/candidate/profile", new
        {
            fullName = "Date Test",
            phone = "0900000001",
            skills = Array.Empty<string>(),
            educations = new[]
            {
                new { school = "U1", startDate = "2026-09-01", endDate = "2025-09-01" }
            },
            experiences = new[]
            {
                new { company = "C1", position = "Dev", startDate = "2026-08-01", endDate = "2026-01-01" }
            },
            projects = Array.Empty<object>()
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
        var fields = body.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToList();
        Assert.Contains("educations[0].endDate", fields);
        Assert.Contains("experiences[0].endDate", fields);
    }

    [Fact]
    public async Task Invalid_phone_link_and_null_list_item_return_400_validation_failed()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, token) = await SeedAccountWithTokenAsync(
            factory.Services, "val@example.com", "Val Test", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();
        SetBearer(client, token);

        var response = await client.PutAsJsonAsync("/api/v1/candidate/profile", new
        {
            fullName = "Val Test",
            phone = "12345",
            skills = new[] { "OK" },
            educations = Array.Empty<object>(),
            experiences = new object?[] { null },
            projects = new[] { new { name = "P1", link = "javascript:alert(1)" } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
        var fields = body.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToList();
        Assert.Contains("phone", fields);
        Assert.Contains("experiences[0]", fields);
        Assert.Contains("projects[0].link", fields);
    }

    [Fact]
    public async Task UC_03_AC_2_requires_candidate_role_and_only_modifies_own_profile()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (_, userAToken) = await SeedAccountWithTokenAsync(
            factory.Services, "a@example.com", "User A", [RoleType.CANDIDATE]);
        var (userB, _) = await SeedAccountWithTokenAsync(
            factory.Services, "b@example.com", "User B", [RoleType.CANDIDATE]);
        var (_, adminToken) = await SeedAccountWithTokenAsync(
            factory.Services, "admin@example.com", "Admin Only", [RoleType.ADMIN]);
        using var client = factory.CreateClient();

        // Unauthenticated -> 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/candidate/profile")).StatusCode);

        // Admin (no CANDIDATE role) -> 403
        SetBearer(client, adminToken);
        var forbidden = await client.GetAsync("/api/v1/candidate/profile");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // User A sending userB's accountId in body still only updates User A
        SetBearer(client, userAToken);
        var putRes = await client.PutAsJsonAsync("/api/v1/candidate/profile", new
        {
            accountId = userB.AccountId,
            fullName = "User A Updated",
            skills = new[] { "SQL" },
            educations = Array.Empty<object>(),
            experiences = Array.Empty<object>(),
            projects = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.OK, putRes.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal("User B", (await db.Accounts.SingleAsync(a => a.AccountId == userB.AccountId)).FullName);
        Assert.Null(await db.CandidateProfiles.FirstOrDefaultAsync(p => p.AccountId == userB.AccountId));
    }

    [PostgresFact]
    public async Task Profile_get_and_put_persists_jsonb_and_arrays_on_isolated_postgres()
    {
        var adminConnBuilder = new NpgsqlConnectionStringBuilder(PostgresFactAttribute.ConnectionString!);
        var testDbName = $"fwork_profile_test_{Guid.NewGuid():N}";
        var testConnBuilder = new NpgsqlConnectionStringBuilder(adminConnBuilder.ConnectionString)
        {
            Database = testDbName
        };

        await using (var adminConn = new NpgsqlConnection(adminConnBuilder.ConnectionString))
        {
            await adminConn.OpenAsync();
            await using var createCmd = adminConn.CreateCommand();
            createCmd.CommandText = $"CREATE DATABASE \"{testDbName}\"";
            await createCmd.ExecuteNonQueryAsync();
        }

        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
                .UseSetting("ConnectionStrings:Default", testConnBuilder.ConnectionString)
                .UseSetting("FrontendUrl", TestFrontendUrl)
                .UseSetting("Seed:Enabled", "false")
                .UseSetting("Jwt:SecretKey", TestJwtSecret));

            using (var initScope = factory.Services.CreateScope())
            {
                var db = initScope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.MigrateAsync();
            }

            var (_, token) = await SeedAccountWithTokenAsync(
                factory.Services, "pgprofile@example.com", "PG User", [RoleType.CANDIDATE]);
            using var client = factory.CreateClient();
            SetBearer(client, token);

            var empty = await client.GetAsync("/api/v1/candidate/profile");
            Assert.Equal(HttpStatusCode.OK, empty.StatusCode);

            var put = await client.PutAsJsonAsync("/api/v1/candidate/profile", new
            {
                fullName = "PG User Updated",
                phone = "0912345678",
                about = "Postgres test.",
                skills = new[] { "PostgreSQL", "C#" },
                educations = new[]
                {
                    new { school = "FPT", major = "SE", startDate = "2024-09-01", endDate = (string?)null }
                },
                experiences = new[]
                {
                    new { company = "FWork", position = "Intern", startDate = "2026-01-01", endDate = "2026-06-01", description = "API" }
                },
                projects = new[]
                {
                    new { name = "Demo", description = "Test", link = "https://example.com" }
                }
            });
            Assert.Equal(HttpStatusCode.OK, put.StatusCode);

            var reloaded = await client.GetAsync("/api/v1/candidate/profile");
            Assert.Equal(HttpStatusCode.OK, reloaded.StatusCode);
            var val = (await reloaded.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
            Assert.Equal("PG User Updated", val.GetProperty("fullName").GetString());
            Assert.Equal(["PostgreSQL", "C#"], val.GetProperty("skills").EnumerateArray().Select(s => s.GetString()!).ToArray());
            Assert.Equal("FWork", val.GetProperty("experiences")[0].GetProperty("company").GetString());
        }
        finally
        {
            using (var testConn = new NpgsqlConnection(testConnBuilder.ConnectionString))
            {
                NpgsqlConnection.ClearPool(testConn);
            }

            await using var adminConn = new NpgsqlConnection(adminConnBuilder.ConnectionString);
            await adminConn.OpenAsync();
            await using var dropCmd = adminConn.CreateCommand();
            dropCmd.CommandText = $"DROP DATABASE IF EXISTS \"{testDbName}\" WITH (FORCE)";
            await dropCmd.ExecuteNonQueryAsync();
        }
    }
}
