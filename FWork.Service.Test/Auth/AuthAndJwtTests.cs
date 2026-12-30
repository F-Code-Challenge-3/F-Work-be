using FWork.Repository.Entities;
using FWork.Service.AuthService.Validator;
using FWork.Service.Exceptions;
using FWork.Service.Test.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AuthSvc = FWork.Service.AuthService;
using JwtSvc = FWork.Service.JwtService;

namespace FWork.Service.Test.Auth;

public sealed class AuthAndJwtTests
{
    private static (AuthSvc.Service Service, JwtSvc.Service Jwt, PasswordHasher<Account> Hasher) CreateAuth(
        FWork.Repository.AppDbContext db)
    {
        var opts = Options.Create(new JwtSvc.JwtOptions
        {
            Issuer = "FWork",
            Audience = "FWork.Client",
            SecretKey = "0123456789abcdef0123456789abcdef0123456789abcdef",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        });
        var jwt = new JwtSvc.Service(opts);
        var hasher = new PasswordHasher<Account>();
        var service = new AuthSvc.Service(db, jwt, opts, new RegisterRequestValidator(), new LoginRequestValidator(), hasher);
        return (service, jwt, hasher);
    }

    [Fact]
    public async Task Login_IdenticalErrorMessage_LockoutAfter5Failures_AndLogoutRevokesRefresh()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var (auth, _, _) = CreateAuth(db);


        var accountToCreate = new Account { AccountId = Guid.NewGuid(), Email = "u1@example.com" };
        accountToCreate.PasswordHash = new PasswordHasher<Account>().HashPassword(accountToCreate, "Password123");
        db.Accounts.Add(accountToCreate);
        await db.SaveChangesAsync();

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
}
