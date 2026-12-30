using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CandidateProfiles = FWork.Service.CandidateProfileService;

namespace FWork.API.Controllers;

[Route("api/v1/candidate/profile")]
[Authorize(Policy = AuthConstants.CandidatePolicy)]
public sealed class CandidateProfileController(
    CandidateProfiles.ICandidateProfileService profileService) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<CandidateProfiles.Response.ProfileResponse>>> Get(CancellationToken ct)
        => Success(await profileService.GetAsync(AccountId, ct));

    [HttpPut]
    public async Task<ActionResult<ApiResponse<CandidateProfiles.Response.ProfileResponse>>> Update(
        [FromBody] CandidateProfiles.Request.UpdateProfileRequest request,
        CancellationToken ct)
        => Success(await profileService.UpdateAsync(AccountId, request, ct));
}
