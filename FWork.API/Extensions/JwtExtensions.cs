using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FWork.API.Constants;
using FWork.API.Filters;
using FWork.API.Models;
using FWork.Repository;
using FWork.Repository.Enum;
using FWork.Service.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Jwt = FWork.Service.JwtService;

namespace FWork.API.Extensions;

public static class JwtExtensions
{
    private const string AccountLockedItemKey = "FWork.AccountLocked";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new SingleEnumJsonConverter(),
            new UtcDateTimeOffsetJsonConverter()
        }
    };

    public static IServiceCollection AddFWorkAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<Jwt.JwtOptions>(configuration.GetSection(Jwt.JwtOptions.SectionName));
        services.AddSingleton<Jwt.IJwtService, Jwt.Service>();

        var jwtOptions = configuration.GetSection(Jwt.JwtOptions.SectionName).Get<Jwt.JwtOptions>() ?? new Jwt.JwtOptions();
        if (string.IsNullOrWhiteSpace(jwtOptions.SecretKey) || jwtOptions.SecretKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SecretKey must be configured (at least 32 characters) via user-secrets or environment variables.");
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey));

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = key,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    RoleClaimType = ClaimTypes.Role
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        // Allow SignalR to pass access token via query string
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/notifications"))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var sub = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);

                        if (!Guid.TryParse(sub, out var accountId))
                        {
                            context.Fail("Invalid account identifier claim.");
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                        var accountState = await db.Accounts
                            .AsNoTracking()
                            .Where(a => a.AccountId == accountId)
                            .Select(a => new { a.LockedAt })
                            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                        if (accountState is null)
                        {
                            context.Fail("Account no longer exists.");
                            return;
                        }

                        if (accountState.LockedAt is not null)
                        {
                            context.HttpContext.Items[AccountLockedItemKey] = true;
                            context.Fail("Account is locked.");
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        if (context.Response.HasStarted)
                        {
                            return;
                        }

                        context.Response.ContentType = "application/json; charset=utf-8";
                        if (context.HttpContext.Items.ContainsKey(AccountLockedItemKey))
                        {
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            var lockedPayload = ApiResponse<object?>.Fail(
                                StatusCodes.Status403Forbidden,
                                "ACCOUNT_LOCKED",
                                "Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.",
                                context.HttpContext.TraceIdentifier);
                            await context.Response.WriteAsync(JsonSerializer.Serialize(lockedPayload, JsonOptions));
                            return;
                        }

                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        var expiredPayload = ApiResponse<object?>.Fail(
                            StatusCodes.Status401Unauthorized,
                            "SESSION_EXPIRED",
                            "Session expired.",
                            context.HttpContext.TraceIdentifier);
                        await context.Response.WriteAsync(JsonSerializer.Serialize(expiredPayload, JsonOptions));
                    },
                    OnForbidden = async context =>
                    {
                        if (context.Response.HasStarted)
                        {
                            return;
                        }

                        context.Response.ContentType = "application/json; charset=utf-8";
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        var payload = ApiResponse<object?>.Fail(
                            StatusCodes.Status403Forbidden,
                            "ROLE_REQUIRED",
                            "Role required.",
                            context.HttpContext.TraceIdentifier);
                        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthConstants.CandidatePolicy, policy => policy.RequireRole(nameof(RoleType.CANDIDATE)))
            .AddPolicy(AuthConstants.RecruiterPolicy, policy => policy.RequireRole(nameof(RoleType.RECRUITER)))
            .AddPolicy(AuthConstants.AdminPolicy, policy => policy.RequireRole(nameof(RoleType.ADMIN)));

        return services;
    }
}
