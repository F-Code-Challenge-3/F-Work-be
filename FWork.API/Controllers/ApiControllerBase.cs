using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FWork.API.Models;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace FWork.API.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected Guid AccountId
    {
        get
        {
            var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);

            if (!Guid.TryParse(sub, out var id))
            {
                throw new UnauthorizedException("Invalid or missing account claim.", "SESSION_EXPIRED");
            }

            return id;
        }
    }

    protected ActionResult<ApiResponse<T>> Success<T>(T? value, string message = "Success")
        => Ok(ApiResponse<T>.Ok(value, StatusCodes.Status200OK, HttpContext.TraceIdentifier, message));

    protected ActionResult<ApiResponse<object?>> Success(string message = "Success")
        => Ok(ApiResponse<object?>.Ok(null, StatusCodes.Status200OK, HttpContext.TraceIdentifier, message));

    protected ActionResult<ApiResponse<T>> SuccessCreated<T>(T? value, string message = "Created")
        => StatusCode(StatusCodes.Status201Created,
            ApiResponse<T>.Ok(value, StatusCodes.Status201Created, HttpContext.TraceIdentifier, message));

    protected ActionResult<ApiResponse<object?>> SuccessCreated(string message = "Created")
        => StatusCode(StatusCodes.Status201Created,
            ApiResponse<object?>.Ok(null, StatusCodes.Status201Created, HttpContext.TraceIdentifier, message));

    protected ActionResult<ApiResponse<T>> SuccessAccepted<T>(T? value, string message = "Accepted")
        => StatusCode(StatusCodes.Status202Accepted,
            ApiResponse<T>.Ok(value, StatusCodes.Status202Accepted, HttpContext.TraceIdentifier, message));
}
