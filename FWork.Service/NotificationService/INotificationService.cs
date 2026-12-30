using FWork.Repository.Entities;
using FWork.Repository.Enum;

namespace FWork.Service.NotificationService;

public interface INotificationService
{
    /// <summary>
    /// Adds a notification entity to the current AppDbContext so it commits or rolls back
    /// atomically with the caller's transaction (BR-029).
    /// </summary>
    PendingNotification Stage(
        Guid accountId,
        RoleType role,
        NotificationType type,
        Guid? jobId = null,
        string? jobTitle = null,
        Guid? applicationId = null,
        DateTimeOffset? createdAt = null);

    /// <summary>
    /// Stages a notification about an application for one of its two sides.
    /// The application's job and company must already be loaded.
    /// </summary>
    PendingNotification StageForApplication(
        Application application, RoleType recipientRole, NotificationType type, DateTimeOffset createdAt);

    Task TryPushAsync(PendingNotification pending, CancellationToken ct = default);
    Task TryPushManyAsync(IEnumerable<PendingNotification> pendingList, CancellationToken ct = default);
    Task<Response.NotificationListResponse> GetListAsync(Guid accountId, int page, CancellationToken ct);
    Task MarkAsReadAsync(Guid accountId, Guid notificationId, CancellationToken ct);
}
