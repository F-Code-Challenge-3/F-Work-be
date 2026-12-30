namespace FWork.Repository.Entities;

public class RefreshToken
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid AccountId { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    public Account Account { get; set; } = null!;
}
