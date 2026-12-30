using FWork.API.Services;
using Notifications = FWork.Service.NotificationService;

namespace FWork.API.Extensions;

public static class NotificationModuleExtensions
{
    public static IServiceCollection AddNotificationModule(this IServiceCollection services)
    {
        services.AddScoped<Notifications.INotificationRealtimeService, SignalRNotificationRealtimeService>();
        services.AddScoped<Notifications.INotificationService, Notifications.Service>();
        return services;
    }
}
