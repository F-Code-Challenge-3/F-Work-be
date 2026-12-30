using FWork.Repository.Enum;

namespace FWork.Service.JwtService;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "FWork";
    public string Audience { get; set; } = "FWork.Client";
    public string SecretKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public interface IJwtService
{
    string GenerateAccessToken(Guid accountId, string fullName, IEnumerable<RoleType> roles);
    string GenerateRefreshToken();
}
