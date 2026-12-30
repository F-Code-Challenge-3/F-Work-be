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

    public static async Task<Account?> LockAccountByEmailAsync(
        this AppDbContext db,
        string normalizedEmail,
        CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            var ids = await db.Database
                .SqlQuery<Guid>($"SELECT account_id AS \"Value\" FROM \"Account\" WHERE email = {normalizedEmail} FOR UPDATE")
                .ToListAsync(ct);

            if (ids.Count == 0)
            {
                return null;
            }

            var accountId = ids[0];
            return await db.Accounts
                .Include(a => a.Roles)
                .FirstOrDefaultAsync(a => a.AccountId == accountId, ct);
        }

        return await db.Accounts
            .Include(a => a.Roles)
            .FirstOrDefaultAsync(a => a.Email == normalizedEmail, ct);
    }

    public static async Task<Application?> LockApplicationAsync(
        this AppDbContext db,
        Guid applicationId,
        CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            var ids = await db.Database
                .SqlQuery<Guid>($"SELECT application_id AS \"Value\" FROM \"Application\" WHERE application_id = {applicationId} FOR UPDATE")
                .ToListAsync(ct);

            if (ids.Count == 0)
            {
                return null;
            }
        }

        return await db.Applications
            .Include(a => a.Job).ThenInclude(j => j.Company)
            .Include(a => a.Interviews)
            .Include(a => a.Offer)
            .FirstOrDefaultAsync(a => a.ApplicationId == applicationId, ct);
    }

    public static async Task<Job?> LockJobAsync(
        this AppDbContext db,
        Guid jobId,
        CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            var ids = await db.Database
                .SqlQuery<Guid>($"SELECT job_id AS \"Value\" FROM \"Job\" WHERE job_id = {jobId} FOR UPDATE")
                .ToListAsync(ct);

            if (ids.Count == 0)
            {
                return null;
            }
        }

        return await db.Jobs
            .Include(j => j.Company)
            .Include(j => j.Requirements)
            .FirstOrDefaultAsync(j => j.JobId == jobId, ct);
    }
}
