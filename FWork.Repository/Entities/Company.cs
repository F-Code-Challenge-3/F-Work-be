namespace FWork.Repository.Entities;

public class Company
{
    public Guid CompanyId { get; set; }
    public Guid OwnerAccountId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TaxCode { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? Website { get; set; }
    public string? Description { get; set; }
    public Enum.VerificationStatus Status { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public Guid? ReviewedByAccountId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? RejectReason { get; set; }

    public Account OwnerAccount { get; set; } = null!;
    public Account? ReviewedByAccount { get; set; }
    public ICollection<Job> Jobs { get; set; } = [];
}
