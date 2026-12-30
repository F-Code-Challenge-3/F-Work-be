using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Auth = FWork.Service.AuthService;

namespace FWork.API.Controllers;

[Route("api/v1/auth")]
[AllowAnonymous]
public sealed class AuthController(Auth.IAuthService authService) : ApiControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<ApiResponse<object?>>> Register(
        [FromBody] Auth.Request.RegisterRequest request,
        CancellationToken ct)
    {
        await authService.RegisterAsync(request, ct);
        return SuccessCreated();
    }

    [HttpPost("login")]
    public async Task<ActionResult<ApiResponse<Auth.Response.SessionResponse>>> Login(
        [FromBody] Auth.Request.LoginRequest request,
        CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);

        Response.Cookies.Append(AuthConstants.RefreshTokenCookieName, result.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = AuthConstants.RefreshTokenCookiePath,
            Expires = result.RefreshExpiresAt
        });

        return Success(result.Session);
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<ApiResponse<Auth.Response.SessionResponse>>> Refresh(CancellationToken ct)
    {
        Request.Cookies.TryGetValue(AuthConstants.RefreshTokenCookieName, out var refreshToken);
        var session = await authService.RefreshAsync(refreshToken, ct);
        return Success(session);
    }

    [HttpPost("logout")]
    public async Task<ActionResult<ApiResponse<object?>>> Logout(CancellationToken ct)
    {
        Request.Cookies.TryGetValue(AuthConstants.RefreshTokenCookieName, out var refreshToken);
        await authService.LogoutAsync(refreshToken, ct);

        Response.Cookies.Delete(AuthConstants.RefreshTokenCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = AuthConstants.RefreshTokenCookiePath
        });

        return Success();
    }
}
