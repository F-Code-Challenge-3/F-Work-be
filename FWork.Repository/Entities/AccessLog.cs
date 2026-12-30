namespace FWork.Repository.Entities;

public class AccessLog
{
    public Guid AccessLogId { get; set; }
    public Guid AccountId { get; set; }
    public Enum.AccessLogResourceType ResourceType { get; set; }
    public Guid ResourceId { get; set; }
    public DateTimeOffset AccessedAt { get; set; }

    public Account Account { get; set; } = null!;
}
