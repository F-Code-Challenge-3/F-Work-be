using System.Linq.Expressions;
using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FWork.Repository.Extensions;

public static class DatabaseExtensions
{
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

    /// <summary>Đi cặp với <see cref="BeginTransactionIfRelationalAsync"/>, nên tx là null khi test chạy bằng InMemory.</summary>
    public static async Task SaveAndCommitAsync(this AppDbContext db, IDbContextTransaction? tx, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }
    }

    /// <summary>
    /// Khóa các dòng tới hết transaction. Gọi trước khi đọc: yêu cầu khác phải chờ, rồi mới thấy dữ liệu mới.
    /// LINQ không có FOR UPDATE, nhưng UPDATE cũng khóa dòng, nên gán khóa chính bằng chính nó. Không gán cột khác như
    /// Status: khi truy vấn có Take hay Distinct, EF ghi lại giá trị cũ và đè mất thay đổi vừa lưu.
    /// </summary>
    public static async Task LockRowsAsync<TEntity>(
        this AppDbContext db,
        IQueryable<TEntity> rows,
        Expression<Func<TEntity, Guid>> primaryKey,
        CancellationToken ct)
        where TEntity : class
    {
        if (db.Database.IsRelational())
        {
            await rows.ExecuteUpdateAsync(s => s.SetProperty(primaryKey, primaryKey), ct);
        }
    }

    public static async Task<Account?> LockAccountByEmailAsync(
        this AppDbContext db,
        string normalizedEmail,
        CancellationToken ct)
    {
        var accounts = db.Accounts.Where(a => a.Email == normalizedEmail);
        await db.LockRowsAsync(accounts, a => a.AccountId, ct);
        return await accounts.Include(a => a.Roles).FirstOrDefaultAsync(ct);
    }

    public static async Task<Application?> LockApplicationAsync(
        this AppDbContext db,
        Guid applicationId,
        CancellationToken ct)
    {
        var applications = db.Applications.Where(a => a.ApplicationId == applicationId);
        await db.LockRowsAsync(applications, a => a.ApplicationId, ct);
        return await applications
            .Include(a => a.Job).ThenInclude(j => j.Company)
            .Include(a => a.Interviews)
            .Include(a => a.Offer)
            .FirstOrDefaultAsync(ct);
    }

    public static async Task<Job?> LockJobAsync(
        this AppDbContext db,
        Guid jobId,
        CancellationToken ct)
    {
        var jobs = db.Jobs.Where(j => j.JobId == jobId);
        await db.LockRowsAsync(jobs, j => j.JobId, ct);
        return await jobs
            .Include(j => j.Company)
            .Include(j => j.Requirements.OrderBy(r => r.SortOrder))
            .FirstOrDefaultAsync(ct);
    }
}
