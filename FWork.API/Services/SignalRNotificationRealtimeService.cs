using FWork.API.Hubs;
using Microsoft.AspNetCore.SignalR;
using Notifications = FWork.Service.NotificationService;

namespace FWork.API.Services;

public sealed class SignalRNotificationRealtimeService(
    IHubContext<NotificationHub> hubContext) : Notifications.INotificationRealtimeService
{
    public Task PushAsync(Guid accountId, Notifications.Response.NotificationItem notification, CancellationToken ct = default)
        => hubContext.Clients.User(accountId.ToString()).SendAsync("notificationReceived", notification, ct);
}
