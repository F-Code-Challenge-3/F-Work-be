using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.AuthService;
using FWork.Service.AuthService.Validator;
using FWork.Service.Test.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FWork.Service.Test.Auth;

[Collection(PostgresFactAttribute.SharedDatabase)]
public sealed class RegisterApiTests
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

    [Fact]
    public async Task Register_valid_account_returns_201_creates_candidate_only_and_hashes_password()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        using var client = factory.CreateClient();

        const string rawPassword = "  SecurePass123  ";
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            fullName = "  Nguyễn Văn Test  ",
            email = "  Candidate.New@Example.com  ",
            password = rawPassword
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("isSuccess").GetBoolean());
        Assert.Equal(201, body.GetProperty("code").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("value").ValueKind);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();

        var account = await db.Accounts
            .Include(a => a.Roles)
            .Include(a => a.CandidateProfile)
            .SingleAsync();

        Assert.Equal("candidate.new@example.com", account.Email);
        Assert.Equal("Nguyễn Văn Test", account.FullName);
        Assert.NotEqual(rawPassword, account.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(account, account.PasswordHash, rawPassword));
        Assert.NotEqual(
            PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(account, account.PasswordHash, rawPassword.Trim()));
        Assert.Equal([RoleType.CANDIDATE], account.Roles.Select(r => r.Role));
        Assert.NotNull(account.CandidateProfile);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = account.Email, password = rawPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var session = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal(account.AccountId, session.GetProperty("account").GetProperty("accountId").GetGuid());
    }

    [Fact]
    public async Task ST_01_02_duplicate_email_case_insensitive_returns_409_with_email_error()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        using var client = factory.CreateClient();

        var first = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            fullName = "User One",
            email = "a@example.com",
            password = "Password123"
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var duplicate = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            fullName = "User Two",
            email = "A@Example.com",
            password = "Password456"
        });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var body = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("isSuccess").GetBoolean());
        Assert.Equal(409, body.GetProperty("code").GetInt32());
        Assert.Equal("EMAIL_ALREADY_USED", body.GetProperty("errorCode").GetString());
        var error = Assert.Single(body.GetProperty("errors").EnumerateArray());
        Assert.Equal("email", error.GetProperty("field").GetString());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Accounts.CountAsync());
    }

    [Fact]
    public async Task ST_01_03_extra_role_and_roles_fields_are_ignored()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            fullName = "Candidate Role Test",
            email = "tryadmin@example.com",
            password = "Password123",
            role = "ADMIN",
            roles = new[] { "ADMIN", "RECRUITER" }
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roles = await db.AccountRoles.Select(r => r.Role).ToListAsync();
        Assert.Equal([RoleType.CANDIDATE], roles);
    }

    [Theory]
    [InlineData("", "valid@example.com", "Password123", "fullName")]
    [InlineData("Valid User", "", "Password123", "email")]
    [InlineData("Valid User", "abc@localhost", "Password123", "email")]
    [InlineData("Valid User", "valid@example.com", "short", "password")]
    public async Task Register_invalid_input_returns_400_validation_failed(
        string fullName,
        string email,
        string password,
        string expectedField)
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            fullName,
            email,
            password
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
        Assert.Contains(
            body.GetProperty("errors").EnumerateArray(),
            e => e.GetProperty("field").GetString() == expectedField);
    }

    [Fact]
    public void Too_long_email_only_reports_its_length()
    {
        // Email dài phải dừng trước regex, vì regex chạy rất lâu trên chuỗi nhiều dấu chấm.
        var result = new RegisterRequestValidator().Validate(new Request.RegisterRequest
        {
            FullName = "Valid User", Email = "a@" + new string('.', 5000) + " x", Password = "Password123"
        });
        Assert.Equal("Email tối đa 254 ký tự.", Assert.Single(result.Errors).ErrorMessage);
    }

    [PostgresFact]
    public async Task Register_persists_to_postgres_and_maps_unique_email_constraint_to_409()
    {
        var connectionString = PostgresFactAttribute.ConnectionString!;
        var email = $"reg-{Guid.NewGuid():N}@example.com";

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("ConnectionStrings:Default", connectionString)
            .UseSetting("FrontendUrl", TestFrontendUrl)
            .UseSetting("Seed:Enabled", "false")
            .UseSetting("Jwt:SecretKey", TestJwtSecret));

        using (var initScope = factory.Services.CreateScope())
        {
            var db = initScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
        }

        try
        {
            using var client = factory.CreateClient();

            var created = await client.PostAsJsonAsync("/api/v1/auth/register", new
            {
                fullName = "Postgres Test User",
                email = email.ToUpperInvariant(),
                password = "Password123",
                roles = new[] { "ADMIN" }
            });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);

            var duplicate = await client.PostAsJsonAsync("/api/v1/auth/register", new
            {
                fullName = "Postgres Duplicate",
                email,
                password = "Password456"
            });
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            var body = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("EMAIL_ALREADY_USED", body.GetProperty("errorCode").GetString());
            var error = Assert.Single(body.GetProperty("errors").EnumerateArray());
            Assert.Equal("email", error.GetProperty("field").GetString());

            using var verifyScope = factory.Services.CreateScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var saved = await db.Accounts
                .Include(a => a.Roles)
                .Include(a => a.CandidateProfile)
                .SingleAsync(a => a.Email == email);
            Assert.Equal([RoleType.CANDIDATE], saved.Roles.Select(r => r.Role));
            Assert.NotNull(saved.CandidateProfile);
        }
        finally
        {
            using var cleanupScope = factory.Services.CreateScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Accounts.Where(a => a.Email == email).ExecuteDeleteAsync();
        }
    }
}
