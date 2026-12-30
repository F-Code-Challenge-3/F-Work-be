using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FWork.API.Constants;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using JwtSvc = FWork.Service.JwtService;

namespace FWork.Service.Test.Jwt;

public sealed class JwtAuthAndPoliciesTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string TestSecret = "0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Issuer = "FWork";
    private const string Audience = "FWork.Client";

    private readonly WebApplicationFactory<Program> _baseFactory;

    public JwtAuthAndPoliciesTests(WebApplicationFactory<Program> baseFactory)
    {
        _baseFactory = baseFactory;
    }

    private (HttpClient Client, AppDbContext Db, JwtSvc.Service JwtService, IServiceScope Scope) CreateHost()
    {
        var dbName = $"jwt-test-{Guid.NewGuid():N}";
        var jwtOpts = Options.Create(new JwtSvc.JwtOptions
        {
            Issuer = Issuer,
            Audience = Audience,
            SecretKey = TestSecret,
            AccessTokenMinutes = 15
        });

        var factory = _baseFactory.WithWebHostBuilder(host =>
        {
            host.UseSetting("Seed:Enabled", "false");
            host.UseSetting("Jwt:SecretKey", TestSecret);
            host.UseSetting("Jwt:Issuer", Issuer);
            host.UseSetting("Jwt:Audience", Audience);
            host.UseSetting("ConnectionStrings:Default", "Host=localhost");
            host.UseSetting("FrontendUrl", "https://fe.example.com");
            host.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(dbName));
                services.AddControllers().AddApplicationPart(typeof(AuthProbeController).Assembly);
            });
        });

        var client = factory.CreateClient();
        var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (client, db, new JwtSvc.Service(jwtOpts), scope);
    }

    [Fact]
    public void JwtService_Generates15MinTokenWithAllRoles()
    {
        var jwt = new JwtSvc.Service(Options.Create(new JwtSvc.JwtOptions
        {
            Issuer = Issuer,
            Audience = Audience,
            SecretKey = TestSecret,
            AccessTokenMinutes = 15
        }));
        var accountId = Guid.NewGuid();

        var tokenStr = jwt.GenerateAccessToken(accountId, "Two Role User", [RoleType.CANDIDATE, RoleType.RECRUITER]);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(tokenStr);

        Assert.Equal(accountId.ToString(), token.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
        var roles = token.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).ToList();
        Assert.Contains("CANDIDATE", roles);
        Assert.Contains("RECRUITER", roles);
        Assert.InRange((token.ValidTo - token.ValidFrom).TotalMinutes, 14.9, 15.1);
    }

    [Fact]
    public async Task MissingToken_AndExpiredToken_Return401SessionExpired()
    {
        var (client, _, _, scope) = CreateHost();
        using var _ = scope;

        // Missing token
        var noTokenResp = await client.GetAsync("/auth-probe/recruiter");
        Assert.Equal(HttpStatusCode.Unauthorized, noTokenResp.StatusCode);
        using (var doc = JsonDocument.Parse(await noTokenResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("SESSION_EXPIRED", doc.RootElement.GetProperty("errorCode").GetString());
            Assert.EndsWith("Z", doc.RootElement.GetProperty("timestamp").GetString());
        }

        // Expired token
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSecret));
        var expired = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, nameof(RoleType.RECRUITER))
            ],
            notBefore: DateTime.UtcNow.AddMinutes(-20),
            expires: DateTime.UtcNow.AddMinutes(-5),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(expired));

        var expiredResp = await client.GetAsync("/auth-probe/recruiter");
        Assert.Equal(HttpStatusCode.Unauthorized, expiredResp.StatusCode);
        using (var doc = JsonDocument.Parse(await expiredResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("SESSION_EXPIRED", doc.RootElement.GetProperty("errorCode").GetString());
        }
    }

    [Fact]
    public async Task CandidateToken_CallingRecruiterEndpoint_Returns403RoleRequired()
    {
        var (client, db, jwt, scope) = CreateHost();
        using var _ = scope;

        var accountId = Guid.NewGuid();
        db.Accounts.Add(new Account
        {
            AccountId = accountId,
            Email = "cand@example.com",
            PasswordHash = "hash",
            FullName = "Candidate",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", jwt.GenerateAccessToken(accountId, "Candidate", [RoleType.CANDIDATE]));

        var resp = await client.GetAsync("/auth-probe/recruiter");
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("ROLE_REQUIRED", doc.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task LockedAccount_WithValidToken_Returns403AccountLocked()
    {
        var (client, db, jwt, scope) = CreateHost();
        using var _ = scope;

        var accountId = Guid.NewGuid();
        db.Accounts.Add(new Account
        {
            AccountId = accountId,
            Email = "locked@example.com",
            PasswordHash = "hash",
            FullName = "Locked User",
            LockedAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", jwt.GenerateAccessToken(accountId, "Locked User", [RoleType.RECRUITER]));

        var resp = await client.GetAsync("/auth-probe/recruiter");
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("ACCOUNT_LOCKED", doc.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task RecruiterToken_OnActiveAccount_Succeeds()
    {
        var (client, db, jwt, scope) = CreateHost();
        using var _ = scope;

        var accountId = Guid.NewGuid();
        db.Accounts.Add(new Account
        {
            AccountId = accountId,
            Email = "rec@example.com",
            PasswordHash = "hash",
            FullName = "Recruiter",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", jwt.GenerateAccessToken(accountId, "Recruiter", [RoleType.CANDIDATE, RoleType.RECRUITER]));

        var resp = await client.GetAsync("/auth-probe/recruiter");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }
}

[ApiController]
[Route("auth-probe")]
public sealed class AuthProbeController : ControllerBase
{
    [HttpGet("recruiter")]
    [Authorize(Policy = AuthConstants.RecruiterPolicy)]
    public IActionResult RecruiterOnly() => Ok();
}
