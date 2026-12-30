using FWork.Repository;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.Test.Common;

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

        var existingTables = await db.Database
            .SqlQuery<string>($"SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE'")
            .ToListAsync();

        foreach (var expected in ExpectedP1Tables)
        {
            Assert.Contains(expected, existingTables);
        }
    }
}
