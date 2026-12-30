using FWork.Repository.Enum;
using FWork.Service.Test.Common;
using Microsoft.Extensions.Logging.Abstractions;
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
    [Fact]
    public async Task NotificationService_TracksUnreadCount_AndMarkReadIsIdempotent()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var accountId = Guid.NewGuid();
        var realtime = new RecordingRealtimeService();
        var service = new Notifications.Service(db, realtime, NullLogger<Notifications.Service>.Instance);

        var p1 = service.Stage(accountId, RoleType.CANDIDATE, NotificationType.IDENTITY_APPROVED);
        var p2 = service.Stage(accountId, RoleType.CANDIDATE, NotificationType.APPLICATION_SCREENING);
        await db.SaveChangesAsync();
        await service.TryPushManyAsync([p1, p2]);

        var list = await service.GetListAsync(accountId, 1, CancellationToken.None);
        Assert.Equal(2, list.UnreadCount);
        Assert.Equal(2, realtime.Sent.Count);

        await service.MarkAsReadAsync(accountId, p1.Payload.NotificationId, CancellationToken.None);
        await service.MarkAsReadAsync(accountId, p1.Payload.NotificationId, CancellationToken.None);

        var afterRead = await service.GetListAsync(accountId, 1, CancellationToken.None);
        Assert.Equal(1, afterRead.UnreadCount);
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
}
