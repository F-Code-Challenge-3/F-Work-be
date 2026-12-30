using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Notifications = FWork.Service.NotificationService;

namespace FWork.API.Controllers;

[Route("api/v1/notifications")]
[Authorize]
public sealed class NotificationsController(
    Notifications.INotificationService notificationService) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<Notifications.Response.NotificationListResponse>>> GetList(
        [FromQuery] int page = 1,
        CancellationToken ct = default)
        => Success(await notificationService.GetListAsync(AccountId, page, ct));

    [HttpPost("{notificationId:guid}/read")]
    public async Task<ActionResult<ApiResponse<object?>>> MarkAsRead(
        Guid notificationId,
        CancellationToken ct)
    {
        await notificationService.MarkAsReadAsync(AccountId, notificationId, ct);
        return Success();
    }
}
