using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FWork.Service.AuthService;

public sealed partial class Service(
    AppDbContext db,
    IValidator<Request.RegisterRequest> registerValidator,
    IPasswordHasher<Account> passwordHasher) : IAuthService
{
    public async Task RegisterAsync(Request.RegisterRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(registerValidator, request, ct);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (await db.Accounts.AnyAsync(a => a.Email == normalizedEmail, ct))
        {
            throw EmailAlreadyUsed();
        }

        var account = new Account
        {
            AccountId = Guid.NewGuid(),
            Email = normalizedEmail,
            FullName = request.FullName.Trim(),
            FailedLoginCount = 0,
            CreatedAt = DateTimeOffset.UtcNow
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
            throw EmailAlreadyUsed();
        }
    }

    private static ConflictException EmailAlreadyUsed() => new(
        "Email đã được sử dụng.",
        "EMAIL_ALREADY_USED",
        [new FieldError("email", "Email này đã có tài khoản. Vui lòng đăng nhập.")]);
}
