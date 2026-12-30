namespace FWork.Service.AuthService;

public static class Response
{
    public sealed class AccountSummary
    {
        public Guid AccountId { get; init; }
        public string FullName { get; init; } = string.Empty;
        public IReadOnlyList<string> Roles { get; init; } = [];
    }

    public sealed class SessionResponse
    {
        public string AccessToken { get; init; } = string.Empty;
        public AccountSummary Account { get; init; } = null!;
    }

    public sealed record AuthResult(SessionResponse Session, string RefreshToken, DateTimeOffset RefreshExpiresAt);
}
