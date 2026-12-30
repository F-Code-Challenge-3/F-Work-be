namespace FWork.Service.AuthService;

public static class Request
{
    public sealed class RegisterRequest
    {
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public sealed class LoginRequest
    {
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}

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
