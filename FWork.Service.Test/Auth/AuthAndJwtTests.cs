using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.AuthService.Validator;
using FWork.Service.Exceptions;
using FWork.Service.Test.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AuthSvc = FWork.Service.AuthService;
using Jwt = FWork.Service.JwtService;

namespace FWork.Service.Test.Auth;

public sealed class AuthAndJwtTests
{
    private static (AuthSvc.Service Service, Jwt.Service Jwt, PasswordHasher<Account> Hasher) CreateAuth(
        FWork.Repository.AppDbContext db)
    {
        var opts = Options.Create(new Jwt.JwtOptions
        {
            Issuer = "FWork",
            Audience = "FWork.Client",
            SecretKey = "0123456789abcdef0123456789abcdef0123456789abcdef",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        });
        var jwt = new Jwt.Service(opts);
        var hasher = new PasswordHasher<Account>();
        var service = new AuthSvc.Service(db, jwt, opts, new RegisterRequestValidator(), new LoginRequestValidator(), hasher);
        return (service, jwt, hasher);
    }

    [Fact]
    public async Task DemoDataSeeder_IsIdempotent_AndAdminHasOnlyAdminRole()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var hasher = new PasswordHasher<Account>();

        await DemoDataSeeder.SeedAsync(db, p => hasher.HashPassword(new Account(), p), "Demo@1234", "Admin@1234");
        await DemoDataSeeder.SeedAsync(db, p => hasher.HashPassword(new Account(), p), "Demo@1234", "Admin@1234");

        Assert.Equal(6, await db.Accounts.CountAsync());
        Assert.Equal(2, await db.Jobs.CountAsync());
        Assert.Equal(3, await db.Companies.CountAsync());

        var adminRoles = await db.AccountRoles
            .Where(r => r.AccountId == DemoDataSeeder.AdminAccountId)
            .Select(r => r.Role)
            .ToListAsync();
        Assert.Equal([RoleType.ADMIN], adminRoles);
    }

    [Fact]
    public void JwtService_Generates15MinTokenWithAllRoles()
    {
        var opts = Options.Create(new Jwt.JwtOptions
        {
            Issuer = "FWork",
            Audience = "FWork.Client",
            SecretKey = "0123456789abcdef0123456789abcdef0123456789abcdef",
            AccessTokenMinutes = 15
        });
        var jwt = new Jwt.Service(opts);
        var accountId = Guid.NewGuid();

        var tokenStr = jwt.GenerateAccessToken(accountId, "Test User", [RoleType.CANDIDATE, RoleType.RECRUITER]);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(tokenStr);

        Assert.Equal(accountId.ToString(), token.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
        var roles = token.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).ToList();
        Assert.Contains("CANDIDATE", roles);
        Assert.Contains("RECRUITER", roles);
        Assert.InRange((token.ValidTo - token.ValidFrom).TotalMinutes, 14.9, 15.1);
    }

    [Fact]
    public async Task Register_DuplicateEmailCaseInsensitive_Returns409WithEmailField()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (auth, _, _) = CreateAuth(db);

        await auth.RegisterAsync(new AuthSvc.Request.RegisterRequest
        {
            FullName = "A",
            Email = "user@example.com",
            Password = "Password123"
        }, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<ConflictException>(() =>
            auth.RegisterAsync(new AuthSvc.Request.RegisterRequest
            {
                FullName = "B",
                Email = "USER@Example.com",
                Password = "Password123"
            }, CancellationToken.None));

        Assert.Equal("EMAIL_ALREADY_USED", ex.ErrorCode);
        Assert.Contains(ex.Errors, e => e.Field == "email");

        var roles = await db.AccountRoles.Select(r => r.Role).ToListAsync();
        Assert.Equal([RoleType.CANDIDATE], roles);
    }

    [Fact]
    public async Task Login_IdenticalErrorMessage_LockoutAfter5Failures_AndLogoutRevokesRefresh()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (auth, _, _) = CreateAuth(db);

        await auth.RegisterAsync(new AuthSvc.Request.RegisterRequest
        {
            FullName = "User One",
            Email = "u1@example.com",
            Password = "Password123"
        }, CancellationToken.None);

        // ST-02-01: identical error message for wrong email vs wrong password
        var wrongEmail = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            auth.LoginAsync(new AuthSvc.Request.LoginRequest { Email = "nope@example.com", Password = "Password123" }, CancellationToken.None));
        var wrongPass = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            auth.LoginAsync(new AuthSvc.Request.LoginRequest { Email = "u1@example.com", Password = "WrongPassword" }, CancellationToken.None));
        Assert.Equal(wrongEmail.Message, wrongPass.Message);
        Assert.Equal("INVALID_CREDENTIALS", wrongPass.ErrorCode);

        // ST-02-02: 4 more wrong attempts -> 5th locks account for 15 minutes and resets count to 0
        for (var i = 0; i < 3; i++)
        {
            await Assert.ThrowsAsync<UnauthorizedException>(() =>
                auth.LoginAsync(new AuthSvc.Request.LoginRequest { Email = "u1@example.com", Password = "WrongPassword" }, CancellationToken.None));
        }
        var lockEx = await Assert.ThrowsAsync<TooManyRequestsException>(() =>
            auth.LoginAsync(new AuthSvc.Request.LoginRequest { Email = "u1@example.com", Password = "WrongPassword" }, CancellationToken.None));
        Assert.Equal("LOGIN_LOCKED", lockEx.ErrorCode);
        Assert.Equal(900, lockEx.RetryAfterSeconds);

        var account = await db.Accounts.SingleAsync();
        Assert.Equal(0, account.FailedLoginCount);
        Assert.NotNull(account.LoginLockedUntil);

        // Even correct password is rejected while locked with RetryAfterSeconds set
        var stillLockedEx = await Assert.ThrowsAsync<TooManyRequestsException>(() =>
            auth.LoginAsync(new AuthSvc.Request.LoginRequest { Email = "u1@example.com", Password = "Password123" }, CancellationToken.None));
        Assert.NotNull(stillLockedEx.RetryAfterSeconds);
        Assert.InRange(stillLockedEx.RetryAfterSeconds!.Value, 1, 900);

        // Unlock, login, refresh (non-rotating), logout revokes
        account.LoginLockedUntil = null;
        // Add an already-expired refresh token and verify LoginAsync purges it
        db.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = new string('a', 64),
            AccountId = account.AccountId,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();

        var result = await auth.LoginAsync(new AuthSvc.Request.LoginRequest { Email = "u1@example.com", Password = "Password123" }, CancellationToken.None);
        Assert.Equal(1, await db.RefreshTokens.CountAsync());
        var refreshed1 = await auth.RefreshAsync(result.RefreshToken, CancellationToken.None);
        var refreshed2 = await auth.RefreshAsync(result.RefreshToken, CancellationToken.None);
        Assert.NotEmpty(refreshed1.AccessToken);
        Assert.NotEmpty(refreshed2.AccessToken);

        await auth.LogoutAsync(result.RefreshToken, CancellationToken.None);
        await auth.LogoutAsync(result.RefreshToken, CancellationToken.None); // idempotent

        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(result.RefreshToken, CancellationToken.None));
    }

    [Fact]
    public void RegisterValidator_RejectsEmptyAndDotlessEmails()
    {
        var validator = new RegisterRequestValidator();

        var emptyResult = validator.Validate(new AuthSvc.Request.RegisterRequest
        {
            FullName = "Tester",
            Email = "   ",
            Password = "Password123"
        });
        Assert.False(emptyResult.IsValid);
        Assert.Contains(emptyResult.Errors, e => e.PropertyName == "Email");

        var dotlessResult = validator.Validate(new AuthSvc.Request.RegisterRequest
        {
            FullName = "Tester",
            Email = "abc@localhost",
            Password = "Password123"
        });
        Assert.False(dotlessResult.IsValid);
        Assert.Contains(dotlessResult.Errors, e => e.PropertyName == "Email");
    }
}
