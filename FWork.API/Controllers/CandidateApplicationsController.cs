using FWork.API.Constants;
using FWork.API.Models;
using FWork.Service.Common;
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
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<Applications.Response.CandidateApplicationSummary>>>> GetList(
        [FromQuery] string? group,
        [FromQuery] Guid? jobId,
        [FromQuery] int page = 1,
        CancellationToken ct = default)
        => Success(await applicationService.GetCandidateApplicationsAsync(AccountId, group, jobId, page, ct));

    [HttpGet("{applicationId:guid}")]
    public async Task<ActionResult<ApiResponse<Applications.Response.CandidateApplicationDetail>>> GetDetail(
        Guid applicationId,
        CancellationToken ct)
        => Success(await applicationService.GetCandidateDetailAsync(AccountId, applicationId, ct));

    [HttpGet("{applicationId:guid}/cv")]
    public async Task<IActionResult> DownloadCv(
        Guid applicationId,
        CancellationToken ct)
    {
        var result = await applicationService.DownloadCandidateCvAsync(AccountId, applicationId, ct);
        return File(result.Content, "application/pdf", result.FileName);
    }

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
