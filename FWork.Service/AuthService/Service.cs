using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Jwt = FWork.Service.JwtService;

namespace FWork.Service.AuthService;

public interface IAuthService
{
    Task RegisterAsync(Request.RegisterRequest request, CancellationToken ct);
    Task<Response.AuthResult> LoginAsync(Request.LoginRequest request, CancellationToken ct);
    Task<Response.SessionResponse> RefreshAsync(string? refreshToken, CancellationToken ct);
    Task LogoutAsync(string? refreshToken, CancellationToken ct);
}

public sealed partial class Service(
    AppDbContext db,
    Jwt.IJwtService jwtService,
    IOptions<Jwt.JwtOptions> jwtOptions,
    IValidator<Request.RegisterRequest> registerValidator,
    IValidator<Request.LoginRequest> loginValidator,
    IPasswordHasher<Account> passwordHasher) : IAuthService
{
    private const int MaxFailedLoginAttempts = 5;
    private static readonly TimeSpan LoginLockDuration = TimeSpan.FromMinutes(15);
    private const string InvalidCredentialsMessage = "Email hoặc mật khẩu không đúng.";
    private static readonly string DummyPasswordHash = new PasswordHasher<Account>()
        .HashPassword(new Account(), "FWork-Timing-Dummy-Secret!");

    public async Task RegisterAsync(Request.RegisterRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(registerValidator, request, ct);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (await db.Accounts.AnyAsync(a => a.Email == normalizedEmail, ct))
        {
            throw new ConflictException(
                "Email đã được sử dụng.",
                "EMAIL_ALREADY_USED",
                [new FieldError("email", "Email này đã có tài khoản. Vui lòng đăng nhập.")]);
        }

        var now = DateTimeOffset.UtcNow;
        var account = new Account
        {
            AccountId = Guid.NewGuid(),
            Email = normalizedEmail,
            FullName = request.FullName.Trim(),
            FailedLoginCount = 0,
            CreatedAt = now
        };
        account.PasswordHash = passwordHasher.HashPassword(account, request.Password);

        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

        db.Accounts.Add(account);
        db.AccountRoles.Add(new AccountRole
        {
            AccountId = account.AccountId,
            Role = RoleType.CANDIDATE
        });
        db.CandidateProfiles.Add(new CandidateProfile
        {
            AccountId = account.AccountId,
            Skills = [],
            Educations = "[]",
            Experiences = "[]",
            Projects = "[]"
        });

        try
        {
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException(
                "Email đã được sử dụng.",
                "EMAIL_ALREADY_USED",
                [new FieldError("email", "Email này đã có tài khoản. Vui lòng đăng nhập.")]);
        }
    }

    public async Task<Response.AuthResult> LoginAsync(Request.LoginRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(loginValidator, request, ct);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

        var account = await db.LockAccountByEmailAsync(normalizedEmail, ct);

        if (account is null)
        {
            // Mitigate user-enumeration timing difference
            passwordHasher.VerifyHashedPassword(new Account(), DummyPasswordHash, request.Password);
            throw new UnauthorizedException(InvalidCredentialsMessage, "INVALID_CREDENTIALS");
        }

        if (account.LockedAt is not null)
        {
            throw new ForbiddenException("Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.", "ACCOUNT_LOCKED");
        }

        var now = DateTimeOffset.UtcNow;
        if (account.LoginLockedUntil is not null && account.LoginLockedUntil > now)
        {
            var secondsLeft = Math.Max(1, (int)Math.Ceiling((account.LoginLockedUntil.Value - now).TotalSeconds));
            var minutesLeft = Math.Max(1, (int)Math.Ceiling(secondsLeft / 60d));
            throw new TooManyRequestsException(
                $"Bạn đã nhập sai quá nhiều lần. Vui lòng thử lại sau {minutesLeft} phút.",
                "LOGIN_LOCKED",
                secondsLeft);
        }

        var verifyResult = passwordHasher.VerifyHashedPassword(account, account.PasswordHash, request.Password);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            account.FailedLoginCount++;
            if (account.FailedLoginCount >= MaxFailedLoginAttempts)
            {
                account.LoginLockedUntil = now.Add(LoginLockDuration);
                account.FailedLoginCount = 0;
                await db.SaveChangesAsync(ct);
                if (tx is not null)
                {
                    await tx.CommitAsync(ct);
                }

                throw new TooManyRequestsException(
                    "Bạn đã nhập sai 5 lần liên tiếp. Vui lòng thử lại sau 15 phút.",
                    "LOGIN_LOCKED",
                    (int)LoginLockDuration.TotalSeconds);
            }

            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }

            throw new UnauthorizedException(InvalidCredentialsMessage, "INVALID_CREDENTIALS");
        }

        if (verifyResult == PasswordVerificationResult.SuccessRehashNeeded)
        {
            account.PasswordHash = passwordHasher.HashPassword(account, request.Password);
        }

        account.FailedLoginCount = 0;
        account.LoginLockedUntil = null;

        var rawRefreshToken = jwtService.GenerateRefreshToken();
        var refreshExpiresAt = now.AddDays(jwtOptions.Value.RefreshTokenDays);

        // Purge already-expired refresh tokens for this account to prevent unbounded growth
        var expiredTokens = await db.RefreshTokens
            .Where(rt => rt.AccountId == account.AccountId && rt.ExpiresAt <= now)
            .ToListAsync(ct);
        if (expiredTokens.Count > 0)
        {
            db.RefreshTokens.RemoveRange(expiredTokens);
        }

        db.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = SecurityHelpers.Sha256Hex(rawRefreshToken),
            AccountId = account.AccountId,
            ExpiresAt = refreshExpiresAt
        });

        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        var roles = account.Roles.Select(r => r.Role).Distinct().OrderBy(r => r).ToList();
        var session = new Response.SessionResponse
        {
            AccessToken = jwtService.GenerateAccessToken(account.AccountId, account.FullName, roles),
            Account = new Response.AccountSummary
            {
                AccountId = account.AccountId,
                FullName = account.FullName,
                Roles = roles.Select(r => r.ToString()).ToList()
            }
        };

        return new Response.AuthResult(session, rawRefreshToken, refreshExpiresAt);
    }

    public async Task<Response.SessionResponse> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new UnauthorizedException("Session expired.", "SESSION_EXPIRED");
        }

        var tokenHash = SecurityHelpers.Sha256Hex(refreshToken);
        var now = DateTimeOffset.UtcNow;

        var stored = await db.RefreshTokens
            .AsNoTracking()
            .Include(rt => rt.Account).ThenInclude(a => a.Roles)
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash && rt.ExpiresAt > now, ct);

        if (stored is null)
        {
            throw new UnauthorizedException("Session expired.", "SESSION_EXPIRED");
        }

        if (stored.Account.LockedAt is not null)
        {
            throw new ForbiddenException("Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.", "ACCOUNT_LOCKED");
        }

        var roles = stored.Account.Roles.Select(r => r.Role).Distinct().OrderBy(r => r).ToList();
        return new Response.SessionResponse
        {
            AccessToken = jwtService.GenerateAccessToken(stored.Account.AccountId, stored.Account.FullName, roles),
            Account = new Response.AccountSummary
            {
                AccountId = stored.Account.AccountId,
                FullName = stored.Account.FullName,
                Roles = roles.Select(r => r.ToString()).ToList()
            }
        };
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var tokenHash = SecurityHelpers.Sha256Hex(refreshToken);
        var existing = await db.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);
        if (existing is not null)
        {
            db.RefreshTokens.Remove(existing);
            await db.SaveChangesAsync(ct);
        }
    }
}
