using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace FWork.API.Hubs;

[Authorize]
public sealed class NotificationHub : Hub
{
}
