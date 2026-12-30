using FluentValidation;
using FWork.Repository.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Auth = FWork.Service.AuthService;

namespace FWork.API.Extensions;

public static class AuthModuleExtensions
{
    public static IServiceCollection AddAuthModule(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<Auth.Validator.RegisterRequestValidator>();
        services.TryAddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
        services.AddScoped<Auth.IAuthService, Auth.Service>();
        return services;
    }
}
