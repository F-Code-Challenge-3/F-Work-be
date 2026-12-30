using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FWork.Service.NotificationService;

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

    public PendingNotification StageForApplication(
        Application application, RoleType recipientRole, NotificationType type, DateTimeOffset createdAt)
        => Stage(
            recipientRole == RoleType.CANDIDATE ? application.CandidateAccountId : application.Job.Company.OwnerAccountId,
            recipientRole,
            type,
            application.JobId,
            application.Job.Title,
            application.ApplicationId,
            createdAt);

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
