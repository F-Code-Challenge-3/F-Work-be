using FluentValidation;
using Microsoft.Extensions.DependencyInjection.Extensions;
using CandidateProfiles = FWork.Service.CandidateProfileService;

namespace FWork.API.Extensions;

public static class CandidateProfileModuleExtensions
{
    public static IServiceCollection AddCandidateProfileModule(this IServiceCollection services)
    {
        services.TryAddScoped<
            IValidator<CandidateProfiles.Request.UpdateProfileRequest>,
            CandidateProfiles.Validator.UpdateProfileRequestValidator>();
        services.AddScoped<CandidateProfiles.ICandidateProfileService, CandidateProfiles.Service>();
        return services;
    }
}
