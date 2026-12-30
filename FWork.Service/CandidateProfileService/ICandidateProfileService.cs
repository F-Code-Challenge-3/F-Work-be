namespace FWork.Service.CandidateProfileService;

public interface ICandidateProfileService
{
    Task<Response.ProfileResponse> GetAsync(Guid accountId, CancellationToken ct);
    Task<Response.ProfileResponse> UpdateAsync(Guid accountId, Request.UpdateProfileRequest request, CancellationToken ct);
}
