namespace FWork.Service.AuthService;

public interface IAuthService
{
    Task RegisterAsync(Request.RegisterRequest request, CancellationToken ct);
}
