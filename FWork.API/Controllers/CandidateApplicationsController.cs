using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Applications = FWork.Service.ApplicationService;

namespace FWork.API.Controllers;

[Route("api/v1/candidate/applications")]
[Authorize(Policy = AuthConstants.CandidatePolicy)]
public sealed class CandidateApplicationsController(
    Applications.IApplicationService applicationService) : ApiControllerBase
{
    [HttpPost("{applicationId:guid}/withdraw")]
    public async Task<ActionResult<ApiResponse<Applications.Response.CandidateApplicationDetail>>> Withdraw(
        Guid applicationId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] Applications.Request.WithdrawRequest? request,
        CancellationToken ct)
        => Success(await applicationService.WithdrawAsync(AccountId, applicationId, request ?? new(), ct));

    [HttpPost("{applicationId:guid}/offer/accept")]
    public async Task<ActionResult<ApiResponse<Applications.Response.CandidateApplicationDetail>>> AcceptOffer(
        Guid applicationId,
        CancellationToken ct)
        => Success(await applicationService.AcceptOfferAsync(AccountId, applicationId, ct));

    [HttpPost("{applicationId:guid}/offer/decline")]
    public async Task<ActionResult<ApiResponse<Applications.Response.CandidateApplicationDetail>>> DeclineOffer(
        Guid applicationId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] Applications.Request.DeclineOfferRequest? request,
        CancellationToken ct)
        => Success(await applicationService.DeclineOfferAsync(AccountId, applicationId, request ?? new(), ct));
}
