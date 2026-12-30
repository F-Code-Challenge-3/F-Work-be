namespace FWork.Repository.Entities;

public class ApplicationStatusHistory
{
    public Guid ApplicationId { get; set; }
    public Enum.ApplicationStatus ToStatus { get; set; }
    public Enum.ApplicationStatus? FromStatus { get; set; }
    public Guid ChangedByAccountId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset ChangedAt { get; set; }

    public Application Application { get; set; } = null!;
    public Account ChangedByAccount { get; set; } = null!;
}
