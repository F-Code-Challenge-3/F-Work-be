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
}
