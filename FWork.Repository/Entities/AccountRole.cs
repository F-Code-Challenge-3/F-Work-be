namespace FWork.Repository.Entities;

public class AccountRole
{
    public Guid AccountId { get; set; }
    public Enum.RoleType Role { get; set; }

    public Account Account { get; set; } = null!;
}
