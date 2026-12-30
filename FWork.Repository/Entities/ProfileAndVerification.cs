namespace FWork.Repository.Entities;

public class CandidateProfile
{
    public Guid AccountId { get; set; }
    public string? Phone { get; set; }
    public string? About { get; set; }
    public string[] Skills { get; set; } = [];
    public string Educations { get; set; } = "[]";
    public string Experiences { get; set; } = "[]";
    public string Projects { get; set; } = "[]";

    public Account Account { get; set; } = null!;
}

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
