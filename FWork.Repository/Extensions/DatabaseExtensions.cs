using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FWork.Repository.Extensions;

public static class DatabaseExtensions
{
    public static bool IsRelationalDatabase(this AppDbContext db) => db.Database.IsRelational();

    public static async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        this AppDbContext db,
        CancellationToken ct)
    {
        if (!db.Database.IsRelational())
        {
            return null;
        }

        return await db.Database.BeginTransactionAsync(ct);
    }

    public static Task<Account?> LockAccountByEmailAsync(
        this AppDbContext db,
        string normalizedEmail,
        CancellationToken ct)
        => db.Accounts
            .Include(a => a.Roles)
            .FirstOrDefaultAsync(a => a.Email == normalizedEmail, ct);

    public static Task<Application?> LockApplicationAsync(
        this AppDbContext db,
        Guid applicationId,
        CancellationToken ct)
        => db.Applications
            .Include(a => a.Job).ThenInclude(j => j.Company)
            .Include(a => a.Interviews)
            .Include(a => a.Offer)
            .FirstOrDefaultAsync(a => a.ApplicationId == applicationId, ct);

    public static Task<Job?> LockJobAsync(
        this AppDbContext db,
        Guid jobId,
        CancellationToken ct)
        => db.Jobs
            .Include(j => j.Company)
            .Include(j => j.Requirements)
            .FirstOrDefaultAsync(j => j.JobId == jobId, ct);
}
