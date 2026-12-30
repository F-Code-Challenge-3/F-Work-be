namespace FWork.Repository.Entities;

public class Offer
{
    public Guid ApplicationId { get; set; }
    public long Salary { get; set; }
    public DateOnly StartDate { get; set; }
    public DateTimeOffset RespondBy { get; set; }
    public string? Message { get; set; }
    public DateTimeOffset? OverdueNotifiedAt { get; set; }

    public Application Application { get; set; } = null!;
}
