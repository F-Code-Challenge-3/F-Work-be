using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FWork.Service.NotificationService;

public static class Response
{
    public sealed class NotificationItem
    {
        public Guid NotificationId { get; init; }
        public RoleType Role { get; init; }
        public NotificationType Type { get; init; }
        public Guid? JobId { get; init; }
        public string? JobTitle { get; init; }
        public Guid? ApplicationId { get; init; }
        public bool IsRead { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class NotificationListResponse
    {
        public IReadOnlyList<NotificationItem> Items { get; init; } = [];
        public int Page { get; init; }
        public int PageSize { get; init; }
        public int TotalItems { get; init; }
        public int TotalPages { get; init; }
        public int UnreadCount { get; init; }
    }
}

public sealed record PendingNotification(Guid AccountId, Response.NotificationItem Payload);

public interface INotificationRealtimeService
{
    Task PushAsync(Guid accountId, Response.NotificationItem notification, CancellationToken ct = default);
}

public interface INotificationService
{
    PendingNotification Stage(
        Guid accountId,
        RoleType role,
        NotificationType type,
        Guid? jobId = null,
        string? jobTitle = null,
        Guid? applicationId = null,
        DateTimeOffset? createdAt = null);

    Task TryPushAsync(PendingNotification pending, CancellationToken ct = default);
    Task TryPushManyAsync(IEnumerable<PendingNotification> pendingList, CancellationToken ct = default);
    Task<Response.NotificationListResponse> GetListAsync(Guid accountId, int page, CancellationToken ct);
    Task MarkAsReadAsync(Guid accountId, Guid notificationId, CancellationToken ct);
}

public sealed class Service(
    AppDbContext db,
    INotificationRealtimeService realtimeService,
    ILogger<Service> logger) : INotificationService
{
    private const int DefaultPageSize = 10;

    public PendingNotification Stage(
        Guid accountId,
        RoleType role,
        NotificationType type,
        Guid? jobId = null,
        string? jobTitle = null,
        Guid? applicationId = null,
        DateTimeOffset? createdAt = null)
    {
        var timestamp = createdAt ?? DateTimeOffset.UtcNow;
        var entity = new Notification
        {
            NotificationId = Guid.NewGuid(),
            AccountId = accountId,
            Role = role,
            Type = type,
            JobId = jobId,
            ApplicationId = applicationId,
            CreatedAt = timestamp,
            ReadAt = null
        };

        db.Notifications.Add(entity);

        return new PendingNotification(accountId, new Response.NotificationItem
        {
            NotificationId = entity.NotificationId,
            Role = role,
            Type = type,
            JobId = jobId,
            JobTitle = jobTitle,
            ApplicationId = applicationId,
            IsRead = false,
            CreatedAt = timestamp
        });
    }

    public async Task TryPushAsync(PendingNotification pending, CancellationToken ct = default)
    {
        try
        {
            await realtimeService.PushAsync(pending.AccountId, pending.Payload, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to push realtime notification {NotificationId} to account {AccountId}",
                pending.Payload.NotificationId, pending.AccountId);
        }
    }

    public async Task TryPushManyAsync(IEnumerable<PendingNotification> pendingList, CancellationToken ct = default)
    {
        foreach (var pending in pendingList)
        {
            await TryPushAsync(pending, ct);
        }
    }

    public async Task<Response.NotificationListResponse> GetListAsync(Guid accountId, int page, CancellationToken ct)
    {
        var baseQuery = db.Notifications
            .AsNoTracking()
            .Where(n => n.AccountId == accountId);

        var unreadCount = await baseQuery.CountAsync(n => n.ReadAt == null, ct);

        var paged = await baseQuery
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId)
            .Select(n => new Response.NotificationItem
            {
                NotificationId = n.NotificationId,
                Role = n.Role,
                Type = n.Type,
                JobId = n.JobId,
                JobTitle = n.Job != null ? n.Job.Title : null,
                ApplicationId = n.ApplicationId,
                IsRead = n.ReadAt != null,
                CreatedAt = n.CreatedAt
            })
            .ToPagedResultAsync(page, DefaultPageSize, ct);

        return new Response.NotificationListResponse
        {
            Items = paged.Items,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalItems = paged.TotalItems,
            TotalPages = paged.TotalPages,
            UnreadCount = unreadCount
        };
    }

    public async Task MarkAsReadAsync(Guid accountId, Guid notificationId, CancellationToken ct)
    {
        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.NotificationId == notificationId && n.AccountId == accountId, ct)
            ?? throw new NotFoundException("Notification not found.", "NOTIFICATION_NOT_FOUND");

        if (notification.ReadAt is null)
        {
            notification.ReadAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }
}
