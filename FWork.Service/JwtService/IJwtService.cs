using FWork.Repository.Enum;

namespace FWork.Service.JwtService;

public interface IJwtService
{
    string GenerateAccessToken(Guid accountId, string fullName, IEnumerable<RoleType> roles);
    string GenerateRefreshToken();
}
