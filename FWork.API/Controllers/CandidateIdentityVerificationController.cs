using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Verifications = FWork.Service.VerificationService;

namespace FWork.API.Controllers;

[Route("api/v1/candidate/identity-verification")]
[Authorize(Policy = AuthConstants.CandidatePolicy)]
public sealed class CandidateIdentityVerificationController(Verifications.IVerificationService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<Verifications.Response.CandidateIdentityDetail>>> Get(CancellationToken ct)
        => Success(await service.GetIdentityAsync(AccountId, ct));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<Verifications.Response.CandidateIdentityDetail>>> Submit(
        Verifications.Request.SubmitIdentityRequest request, CancellationToken ct)
        => SuccessCreated(await service.SubmitIdentityAsync(AccountId, request, ct));
}
