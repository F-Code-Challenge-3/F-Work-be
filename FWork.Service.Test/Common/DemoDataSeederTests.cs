using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.Test.Common;

[Collection(PostgresFactAttribute.SharedDatabase)]
public sealed class DemoDataSeederTests
{
    private static AppDbContext CreateInMemory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new AppDbContext(options);
    }

    private static async Task AssertSeededStateAsync(AppDbContext db, PasswordHasher<Account> hasher)
    {
        Assert.Equal(6, await db.Accounts.CountAsync());
        Assert.Equal(3, await db.Companies.CountAsync());
        Assert.Equal(2, await db.Jobs.CountAsync());
        Assert.Equal(1, await db.Cvs.CountAsync());

        // BR-002: Admin has ONLY the ADMIN role
        var adminRoles = await db.AccountRoles
            .Where(r => r.AccountId == DemoDataSeeder.AdminAccountId)
            .Select(r => r.Role)
            .ToListAsync();
        Assert.Equal([RoleType.ADMIN], adminRoles);

        // Passwords are hashed and verifiable
        var admin = await db.Accounts.SingleAsync(a => a.AccountId == DemoDataSeeder.AdminAccountId);
        Assert.NotEqual("AdminTest@123", admin.PasswordHash);
        Assert.NotEqual(
            PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(admin, admin.PasswordHash, "AdminTest@123"));

        // BR-048: only fake @example.com emails and TEST-* document numbers
        var emails = await db.Accounts.Select(a => a.Email).ToListAsync();
        Assert.All(emails, e => Assert.EndsWith("@example.com", e));
        var docs = await db.IdentityVerifications.Select(v => v.DocumentNumber).ToListAsync();
        Assert.All(docs, d => Assert.StartsWith("TEST-", d));

        // Job A1 is PUBLISHED and mentions Docker requirement
        var jobA1 = await db.Jobs.Include(j => j.Requirements).SingleAsync(j => j.JobId == DemoDataSeeder.JobA1Id);
        Assert.Equal(JobStatus.PUBLISHED, jobA1.Status);
        Assert.Contains(jobA1.Requirements, r => r.Content.Contains("Docker", StringComparison.OrdinalIgnoreCase));

        // Job B1 is PUBLISHED
        var jobB1 = await db.Jobs.SingleAsync(j => j.JobId == DemoDataSeeder.JobB1Id);
        Assert.Equal(JobStatus.PUBLISHED, jobB1.Status);
    }

    [Fact]
    public async Task SeedAsync_IsIdempotent_MatchesSystemTestReadme_AndUsesFakeData()
    {
        await using var db = CreateInMemory();
        var hasher = new PasswordHasher<Account>();

        await DemoDataSeeder.SeedAsync(db, p => hasher.HashPassword(new Account(), p), "DemoTest@123", "AdminTest@123");
        await DemoDataSeeder.SeedAsync(db, p => hasher.HashPassword(new Account(), p), "DemoTest@123", "AdminTest@123");

        await AssertSeededStateAsync(db, hasher);
    }

    [Fact]
    public async Task Startup_seed_does_not_grant_admin_to_an_existing_account_with_the_same_email()
    {
        await using var db = CreateInMemory();
        db.Accounts.Add(new Account { AccountId = Guid.NewGuid(), Email = "admin@example.com" });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DemoDataSeeder.SeedAsync(db, _ => "hash", "demo", "admin"));

        Assert.Empty(await db.AccountRoles.ToListAsync());
    }

    [PostgresFact]
    public async Task SeedAsync_IsIdempotent_OnRealPostgres()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(PostgresFactAttribute.ConnectionString)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();

        var hasher = new PasswordHasher<Account>();
        await DemoDataSeeder.SeedAsync(db, p => hasher.HashPassword(new Account(), p), "DemoTest@123", "AdminTest@123");
        await DemoDataSeeder.SeedAsync(db, p => hasher.HashPassword(new Account(), p), "DemoTest@123", "AdminTest@123");

        await AssertSeededStateAsync(db, hasher);
    }
}
