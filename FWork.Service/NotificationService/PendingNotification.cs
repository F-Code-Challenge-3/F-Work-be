namespace FWork.Service.NotificationService;

public sealed record PendingNotification(Guid AccountId, Response.NotificationItem Payload);
