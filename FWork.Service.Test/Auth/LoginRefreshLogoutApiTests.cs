using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FWork.API.Constants;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.Common;
using FWork.Service.Test.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace FWork.Service.Test.Auth;

public sealed class LoginRefreshLogoutApiTests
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

    private static async Task<Account> SeedAccountAsync(
        IServiceProvider services,
        string email,
        string password,
        RoleType[] roles,
        DateTimeOffset? lockedAt = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();

        var account = new Account
        {
            AccountId = Guid.NewGuid(),
            Email = email.ToLowerInvariant(),
            FullName = "Auth Test User",
            FailedLoginCount = 0,
            LockedAt = lockedAt,
            CreatedAt = DateTimeOffset.UtcNow
        };
        account.PasswordHash = hasher.HashPassword(account, password);
        db.Accounts.Add(account);
        foreach (var role in roles)
        {
            db.AccountRoles.Add(new AccountRole { AccountId = account.AccountId, Role = role });
        }

        await db.SaveChangesAsync();
        return account;
    }

    private static string ExtractCookieValue(HttpResponseMessage response, string cookieName)
    {
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var values));
        var match = values.Single(v => v.StartsWith(cookieName + "=", StringComparison.Ordinal));
        var firstPart = match.Split(';')[0];
        return firstPart[(cookieName.Length + 1)..];
    }

    [Fact]
    public async Task Login_returns_session_with_all_roles_sets_secure_httponly_cookie_and_stores_sha256_hash_only()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var account = await SeedAccountAsync(
            factory.Services,
            "multi@example.com",
            "Password123",
            [RoleType.CANDIDATE, RoleType.RECRUITER]);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "MULTI@EXAMPLE.COM",
            password = "Password123"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("isSuccess").GetBoolean());
        var value = body.GetProperty("value");
        Assert.False(string.IsNullOrWhiteSpace(value.GetProperty("accessToken").GetString()));
        var acct = value.GetProperty("account");
        Assert.Equal(account.AccountId.ToString(), acct.GetProperty("accountId").GetString());
        var roles = acct.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("CANDIDATE", roles);
        Assert.Contains("RECRUITER", roles);

        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains($"{AuthConstants.RefreshTokenCookieName}=", setCookie);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"path={AuthConstants.RefreshTokenCookiePath}", setCookie, StringComparison.OrdinalIgnoreCase);

        var rawToken = ExtractCookieValue(response, AuthConstants.RefreshTokenCookieName);
        var expectedHash = SecurityHelpers.Sha256Hex(rawToken);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.RefreshTokens.SingleAsync();
        Assert.Equal(expectedHash, stored.TokenHash);
        Assert.NotEqual(rawToken, stored.TokenHash);
    }

    [Fact]
    public async Task ST_02_01_wrong_email_and_wrong_password_return_identical_error()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        await SeedAccountAsync(factory.Services, "exists@example.com", "Password123", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        var wrongEmail = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "missing@example.com",
            password = "Password123"
        });
        var wrongPassword = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "exists@example.com",
            password = "WrongPassword!"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);

        var body1 = await wrongEmail.Content.ReadFromJsonAsync<JsonElement>();
        var body2 = await wrongPassword.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("INVALID_CREDENTIALS", body1.GetProperty("errorCode").GetString());
        Assert.Equal(body1.GetProperty("errorCode").GetString(), body2.GetProperty("errorCode").GetString());
        Assert.Equal(body1.GetProperty("message").GetString(), body2.GetProperty("message").GetString());
    }

    [Fact]
    public async Task ST_02_02_five_consecutive_failures_lock_login_for_15_minutes_even_for_correct_password()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        await SeedAccountAsync(factory.Services, "lockme@example.com", "CorrectPass123", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient();

        for (var i = 0; i < 4; i++)
        {
            var fail = await client.PostAsJsonAsync("/api/v1/auth/login", new
            {
                email = "lockme@example.com",
                password = "WrongPassword"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, fail.StatusCode);
        }

        var fifth = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "lockme@example.com",
            password = "WrongPassword"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, fifth.StatusCode);
        Assert.True(fifth.Headers.Contains("Retry-After"));
        var fifthBody = await fifth.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("LOGIN_LOCKED", fifthBody.GetProperty("errorCode").GetString());

        var validWhileLocked = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "lockme@example.com",
            password = "CorrectPass123"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, validWhileLocked.StatusCode);
        Assert.True(validWhileLocked.Headers.Contains("Retry-After"));
        var lockedBody = await validWhileLocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("LOGIN_LOCKED", lockedBody.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Locked_account_returns_403_account_locked_on_login_and_refresh()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var account = await SeedAccountAsync(
            factory.Services,
            "banned@example.com",
            "Password123",
            [RoleType.CANDIDATE],
            lockedAt: null);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var loginOk = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "banned@example.com",
            password = "Password123"
        });
        Assert.Equal(HttpStatusCode.OK, loginOk.StatusCode);
        var refreshCookie = ExtractCookieValue(loginOk, AuthConstants.RefreshTokenCookieName);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.Accounts.SingleAsync(a => a.AccountId == account.AccountId);
            entity.LockedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var lockedLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "banned@example.com",
            password = "Password123"
        });
        Assert.Equal(HttpStatusCode.Forbidden, lockedLogin.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", (await lockedLogin.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString());

        using var refreshReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        refreshReq.Headers.Add("Cookie", $"{AuthConstants.RefreshTokenCookieName}={refreshCookie}");
        var lockedRefresh = await client.SendAsync(refreshReq);
        Assert.Equal(HttpStatusCode.Forbidden, lockedRefresh.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", (await lockedRefresh.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Refresh_does_not_rotate_token_and_ST_02_03_logout_revokes_and_is_idempotent()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        await SeedAccountAsync(factory.Services, "session@example.com", "Password123", [RoleType.CANDIDATE]);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "session@example.com",
            password = "Password123"
        });
        var rawToken = ExtractCookieValue(login, AuthConstants.RefreshTokenCookieName);
        var hashBefore = SecurityHelpers.Sha256Hex(rawToken);

        using (var refreshReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh"))
        {
            refreshReq.Headers.Add("Cookie", $"{AuthConstants.RefreshTokenCookieName}={rawToken}");
            var refreshRes = await client.SendAsync(refreshReq);
            Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
            Assert.False(refreshRes.Headers.Contains("Set-Cookie"));
            var body = await refreshRes.Content.ReadFromJsonAsync<JsonElement>();
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("value").GetProperty("accessToken").GetString()));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await db.RefreshTokens.SingleAsync();
            Assert.Equal(hashBefore, stored.TokenHash);
        }

        using (var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout"))
        {
            logoutReq.Headers.Add("Cookie", $"{AuthConstants.RefreshTokenCookieName}={rawToken}");
            var logoutRes = await client.SendAsync(logoutReq);
            Assert.Equal(HttpStatusCode.OK, logoutRes.StatusCode);
        }

        using (var refreshAfterLogout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh"))
        {
            refreshAfterLogout.Headers.Add("Cookie", $"{AuthConstants.RefreshTokenCookieName}={rawToken}");
            var refreshRes = await client.SendAsync(refreshAfterLogout);
            Assert.Equal(HttpStatusCode.Unauthorized, refreshRes.StatusCode);
            Assert.Equal("SESSION_EXPIRED", (await refreshRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString());
        }

        var secondLogout = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.OK, secondLogout.StatusCode);
    }

    [PostgresFact]
    public async Task Login_refresh_logout_works_end_to_end_on_postgres()
    {
        // Use an isolated temporary database so parallel xUnit tests (e.g. DemoDataSeederTests)
        // never observe extra Account rows in the shared CI database.
        var adminConnBuilder = new NpgsqlConnectionStringBuilder(PostgresFactAttribute.ConnectionString!);
        var testDbName = $"fwork_auth_test_{Guid.NewGuid():N}";
        var testConnBuilder = new NpgsqlConnectionStringBuilder(adminConnBuilder.ConnectionString)
        {
            Database = testDbName
        };
        var email = $"auth-{Guid.NewGuid():N}@example.com";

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

            var account = await SeedAccountAsync(factory.Services, email, "PgPassword123", [RoleType.CANDIDATE, RoleType.RECRUITER]);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

            var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "PgPassword123" });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            var rawToken = ExtractCookieValue(login, AuthConstants.RefreshTokenCookieName);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var stored = await db.RefreshTokens.SingleAsync(rt => rt.AccountId == account.AccountId);
                Assert.Equal(SecurityHelpers.Sha256Hex(rawToken), stored.TokenHash);
            }

            using (var refreshReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh"))
            {
                refreshReq.Headers.Add("Cookie", $"{AuthConstants.RefreshTokenCookieName}={rawToken}");
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(refreshReq)).StatusCode);
            }

            using (var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout"))
            {
                logoutReq.Headers.Add("Cookie", $"{AuthConstants.RefreshTokenCookieName}={rawToken}");
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(logoutReq)).StatusCode);
            }

            using (var refreshReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh"))
            {
                refreshReq.Headers.Add("Cookie", $"{AuthConstants.RefreshTokenCookieName}={rawToken}");
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(refreshReq)).StatusCode);
            }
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
