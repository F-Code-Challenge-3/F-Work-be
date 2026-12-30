using FWork.Repository.Enum;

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
