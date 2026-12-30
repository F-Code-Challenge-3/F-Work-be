using FWork.Repository;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.Test.Common;

[Collection(PostgresFactAttribute.SharedDatabase)]
public sealed class SchemaMigrationTests
{
    private static readonly string[] ExpectedP1Tables =
    [
        "Account",
        "AccountRole",
        "RefreshToken",
        "CandidateProfile",
        "IdentityVerification",
        "Company",
        "Job",
        "JobRequirement",
        "Cv",
        "Application",
        "ApplicationStatusHistory",
        "Interview",
        "Offer",
        "Notification",
        "AiTask",
        "AccessLog"
    ];

    private static AppDbContext CreateModelOnlyContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=fwork_model_check;Username=postgres;Password=postgres")
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public void EfModel_MatchesLatestMigrationSnapshot()
    {
        using var db = CreateModelOnlyContext();
        Assert.False(db.Database.HasPendingModelChanges(),
            "EF Core model differs from the InitialP1Schema migration snapshot.");
    }

    [Fact]
    public void EfModel_ContainsAll16P1Tables()
    {
        using var db = CreateModelOnlyContext();
        var tableNames = db.Model.GetEntityTypes()
            .Select(e => e.GetTableName())
            .Where(t => t is not null)
            .Distinct()
            .ToHashSet(StringComparer.Ordinal);

        foreach (var expected in ExpectedP1Tables)
        {
            Assert.Contains(expected, tableNames);
        }

        Assert.Equal(16, tableNames.Count);
    }

    [PostgresFact]
    public async Task MigrateAsync_AppliesCleanlyAndCreatesAll16Tables()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(PostgresFactAttribute.ConnectionString)
            .Options;
        await using var db = new AppDbContext(options);

        await db.Database.MigrateAsync();

        // Đọc một dòng của mỗi bảng: thiếu bảng hay thiếu cột thì câu truy vấn báo lỗi.
        IQueryable<object>[] tables =
        [
            db.Accounts, db.AccountRoles, db.RefreshTokens, db.CandidateProfiles, db.IdentityVerifications,
            db.Companies, db.Jobs, db.JobRequirements, db.Cvs, db.Applications, db.ApplicationStatusHistories,
            db.Interviews, db.Offers, db.Notifications, db.AiTasks, db.AccessLogs
        ];
        Assert.Equal(ExpectedP1Tables.Length, tables.Length);
        foreach (var table in tables)
        {
            await table.FirstOrDefaultAsync();
        }
    }
}
