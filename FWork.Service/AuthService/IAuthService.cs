namespace FWork.Service.AuthService;

public interface IAuthService
{
    Task RegisterAsync(Request.RegisterRequest request, CancellationToken ct);
    Task<Response.AuthResult> LoginAsync(Request.LoginRequest request, CancellationToken ct);
    Task<Response.SessionResponse> RefreshAsync(string? refreshToken, CancellationToken ct);
    Task LogoutAsync(string? refreshToken, CancellationToken ct);
}
