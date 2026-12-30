namespace FWork.Repository.Entities;

public class IdentityVerification
{
    public Guid IdentityVerificationId { get; set; }
    public Guid AccountId { get; set; }
    public string DocumentNumber { get; set; } = string.Empty;
    public Enum.VerificationStatus Status { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public Guid? ReviewedByAccountId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? RejectReason { get; set; }

    public Account Account { get; set; } = null!;
    public Account? ReviewedByAccount { get; set; }
}
