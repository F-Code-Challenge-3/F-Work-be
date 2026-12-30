namespace FWork.Service.NotificationService;

public interface INotificationRealtimeService
{
    Task PushAsync(Guid accountId, Response.NotificationItem notification, CancellationToken ct = default);
}
