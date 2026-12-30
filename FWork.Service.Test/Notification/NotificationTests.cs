using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.JwtService;
using FWork.Service.NotificationService;
using FWork.Service.Test.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.Test.Notification;

public sealed class ThrowingRealtimeService : Notifications.INotificationRealtimeService
{
    public Task PushAsync(Guid accountId, Notifications.Response.NotificationItem notification, CancellationToken ct = default)
        => throw new InvalidOperationException("SignalR down");
}

public sealed class RecordingRealtimeService : Notifications.INotificationRealtimeService
{
    public List<(Guid AccountId, Notifications.Response.NotificationItem Item)> Sent { get; } = [];

    public Task PushAsync(Guid accountId, Notifications.Response.NotificationItem notification, CancellationToken ct = default)
    {
        Sent.Add((accountId, notification));
        return Task.CompletedTask;
    }
}

public sealed class NotificationTests
{
    private const string TestFrontendUrl = "https://fe.example.com";
    private const string TestJwtSecret = "0123456789abcdef0123456789abcdef";

    private static readonly string[] ExpectedUc18Types =
    [
        "IDENTITY_APPROVED",
        "IDENTITY_REJECTED",
        "APPLICATION_SCREENING",
        "APPLICATION_REJECTED",
        "INTERVIEW_SCHEDULED",
        "INTERVIEW_RESCHEDULED",
        "OFFER_SENT",
        "OFFER_WITHDRAWN",
        "COMPANY_APPROVED",
        "COMPANY_REJECTED",
        "JOB_APPROVED",
        "JOB_REJECTED",
        "APPLICATION_SUBMITTED",
        "APPLICATION_WITHDRAWN",
        "INTERVIEW_CONFIRMED",
        "INTERVIEW_RESCHEDULE_REQUESTED",
        "OFFER_ACCEPTED",
        "OFFER_DECLINED",
        "AI_ANALYSIS_DONE",
        "OFFER_OVERDUE"
    ];

    private static WebApplicationFactory<Program> CreateInMemoryFactory(string databaseName)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("ConnectionStrings:Default", "Host=localhost")
            .UseSetting("FrontendUrl", TestFrontendUrl)
            .UseSetting("Seed:Enabled", "false")
            .UseSetting("Jwt:SecretKey", TestJwtSecret)
            .ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(databaseName));
            }));
    }

    private static async Task<(Account Account, string Token)> SeedAccountWithTokenAsync(
        IServiceProvider services,
        string email,
        RoleType[] roles)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtService>();

        var account = new Account
        {
            AccountId = Guid.NewGuid(),
            Email = email.ToLowerInvariant(),
            FullName = "Notif User",
            PasswordHash = "hashed",
            FailedLoginCount = 0,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Accounts.Add(account);
        foreach (var role in roles)
        {
            db.AccountRoles.Add(new AccountRole { AccountId = account.AccountId, Role = role });
        }

        await db.SaveChangesAsync();
        return (account, jwt.GenerateAccessToken(account.AccountId, account.FullName, roles));
    }

    private static void SetBearer(HttpClient client, string token)
        => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    [Fact]
    public void NotificationType_enum_contains_all_20_uc18_types()
    {
        var actual = Enum.GetNames<NotificationType>();
        Assert.Equal(ExpectedUc18Types.OrderBy(x => x), actual.OrderBy(x => x));
    }

    [Fact]
    public async Task Get_list_is_paginated_newest_first_isolated_per_user_and_counts_all_unread()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (owner, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "owner@example.com", [RoleType.CANDIDATE]);
        var (other, _) = await SeedAccountWithTokenAsync(factory.Services, "other@example.com", [RoleType.CANDIDATE]);

        var baseTime = new DateTimeOffset(2027, 1, 10, 8, 0, 0, TimeSpan.Zero);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var svc = scope.ServiceProvider.GetRequiredService<INotificationService>();

            for (var i = 0; i < 12; i++)
            {
                svc.Stage(owner.AccountId, RoleType.CANDIDATE, NotificationType.IDENTITY_APPROVED, createdAt: baseTime.AddMinutes(i));
            }

            // Another user's notification must never leak
            svc.Stage(other.AccountId, RoleType.CANDIDATE, NotificationType.COMPANY_APPROVED, createdAt: baseTime.AddMinutes(99));
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        // Unauthenticated -> 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/notifications")).StatusCode);

        SetBearer(client, ownerToken);
        var page1Res = await client.GetAsync("/api/v1/notifications?page=1");
        Assert.Equal(HttpStatusCode.OK, page1Res.StatusCode);
        var page1 = (await page1Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");

        Assert.Equal(1, page1.GetProperty("page").GetInt32());
        Assert.Equal(10, page1.GetProperty("pageSize").GetInt32());
        Assert.Equal(12, page1.GetProperty("totalItems").GetInt32());
        Assert.Equal(2, page1.GetProperty("totalPages").GetInt32());
        Assert.Equal(12, page1.GetProperty("unreadCount").GetInt32());

        var items = page1.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(10, items.Count);
        Assert.True(items[0].GetProperty("createdAt").GetDateTimeOffset() > items[1].GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("jobId").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("jobTitle").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("applicationId").ValueKind);

        // BR-030 / UC-18/AC-3: only safe summary fields are exposed
        var allowedProps = new HashSet<string>
        {
            "notificationId", "role", "type", "jobId", "jobTitle", "applicationId", "isRead", "createdAt"
        };
        Assert.All(items[0].EnumerateObject(), prop => Assert.Contains(prop.Name, allowedProps));

        var page2Res = await client.GetAsync("/api/v1/notifications?page=2");
        var page2 = (await page2Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal(2, page2.GetProperty("items").GetArrayLength());
        Assert.Equal(12, page2.GetProperty("unreadCount").GetInt32());
    }

    [Fact]
    public async Task Mark_as_read_is_idempotent_and_rejects_other_users_notification_with_404()
    {
        using var factory = CreateInMemoryFactory(Guid.NewGuid().ToString("N"));
        var (owner, ownerToken) = await SeedAccountWithTokenAsync(factory.Services, "readowner@example.com", [RoleType.CANDIDATE]);
        var (_, otherToken) = await SeedAccountWithTokenAsync(factory.Services, "readother@example.com", [RoleType.CANDIDATE]);

        Guid notifId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var svc = scope.ServiceProvider.GetRequiredService<INotificationService>();
            notifId = svc.Stage(owner.AccountId, RoleType.CANDIDATE, NotificationType.IDENTITY_APPROVED).Payload.NotificationId;
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        // Other user gets 404
        SetBearer(client, otherToken);
        var otherRes = await client.PostAsync($"/api/v1/notifications/{notifId}/read", null);
        Assert.Equal(HttpStatusCode.NotFound, otherRes.StatusCode);

        // Owner marks read twice -> both 200 and value = null
        SetBearer(client, ownerToken);
        var first = await client.PostAsync($"/api/v1/notifications/{notifId}/read", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value").ValueKind);

        var second = await client.PostAsync($"/api/v1/notifications/{notifId}/read", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var list = (await (await client.GetAsync("/api/v1/notifications")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal(0, list.GetProperty("unreadCount").GetInt32());
        Assert.True(list.GetProperty("items")[0].GetProperty("isRead").GetBoolean());
    }

    [Fact]
    public async Task TryPushManyAsync_sends_each_notification_to_its_own_account()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var realtime = new RecordingRealtimeService();
        var service = new Notifications.Service(db, realtime, NullLogger<Notifications.Service>.Instance);
        var first = service.Stage(Guid.NewGuid(), RoleType.CANDIDATE, NotificationType.IDENTITY_APPROVED);
        var second = service.Stage(Guid.NewGuid(), RoleType.RECRUITER, NotificationType.JOB_APPROVED);

        await service.TryPushManyAsync([first, second]);

        Assert.Equal([(first.AccountId, first.Payload), (second.AccountId, second.Payload)], realtime.Sent);
    }

    [Fact]
    public async Task TryPushAsync_SwallowsRealtimeErrors()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var service = new Notifications.Service(db, new ThrowingRealtimeService(), NullLogger<Notifications.Service>.Instance);
        var pending = service.Stage(Guid.NewGuid(), RoleType.RECRUITER, NotificationType.JOB_APPROVED);
        await db.SaveChangesAsync();

        await service.TryPushAsync(pending, CancellationToken.None);
    }

    [PostgresFact]
    public async Task Staged_notification_rolls_back_with_business_transaction_and_persists_on_commit()
    {
        var connection = new NpgsqlConnectionStringBuilder(PostgresFactAttribute.ConnectionString)
        {
            Database = $"fwork_notif_test_{Guid.NewGuid():N}"
        }.ConnectionString;
        await using var testDb = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);

        try
        {
            await testDb.Database.MigrateAsync();
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
                .UseSetting("ConnectionStrings:Default", connection)
                .UseSetting("FrontendUrl", TestFrontendUrl)
                .UseSetting("Seed:Enabled", "false")
                .UseSetting("Jwt:SecretKey", TestJwtSecret));

            var (owner, token) = await SeedAccountWithTokenAsync(factory.Services, "tx@example.com", [RoleType.CANDIDATE]);

            // 1. Rolled-back transaction must leave NO notification
            using (var rollbackScope = factory.Services.CreateScope())
            {
                var db = rollbackScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var svc = rollbackScope.ServiceProvider.GetRequiredService<INotificationService>();
                await using var tx = await db.Database.BeginTransactionAsync();
                svc.Stage(owner.AccountId, RoleType.CANDIDATE, NotificationType.IDENTITY_APPROVED);
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
            }

            using (var verifyScope = factory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Equal(0, await db.Notifications.CountAsync());
            }

            // 2. Committed transaction persists and is visible when user opens page (UC-18/AC-1)
            using (var commitScope = factory.Services.CreateScope())
            {
                var db = commitScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var svc = commitScope.ServiceProvider.GetRequiredService<INotificationService>();
                await using var tx = await db.Database.BeginTransactionAsync();
                svc.Stage(owner.AccountId, RoleType.CANDIDATE, NotificationType.IDENTITY_APPROVED);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }

            using var client = factory.CreateClient();
            SetBearer(client, token);
            var res = await client.GetAsync("/api/v1/notifications");
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var val = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
            Assert.Equal(1, val.GetProperty("totalItems").GetInt32());
            Assert.Equal(1, val.GetProperty("unreadCount").GetInt32());
            Assert.Equal("IDENTITY_APPROVED", val.GetProperty("items")[0].GetProperty("type").GetString());
        }
        finally
        {
            await testDb.Database.EnsureDeletedAsync();
        }
    }
}
