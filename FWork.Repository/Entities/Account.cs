namespace FWork.Repository.Entities;

public class Account
{
    public Guid AccountId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public short FailedLoginCount { get; set; }
    public DateTimeOffset? LoginLockedUntil { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<AccountRole> Roles { get; set; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
    public CandidateProfile? CandidateProfile { get; set; }
    public ICollection<IdentityVerification> IdentityVerifications { get; set; } = [];
    public Company? Company { get; set; }
    public ICollection<Cv> Cvs { get; set; } = [];
    public ICollection<Application> Applications { get; set; } = [];
    public ICollection<Notification> Notifications { get; set; } = [];
    public ICollection<AccessLog> AccessLogs { get; set; } = [];
}

public class AccountRole
{
    public Guid AccountId { get; set; }
    public Enum.RoleType Role { get; set; }

    public Account Account { get; set; } = null!;
}

public class RefreshToken
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid AccountId { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    public Account Account { get; set; } = null!;
}
