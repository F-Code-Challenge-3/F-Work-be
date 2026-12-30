using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Applications = FWork.Service.ApplicationService;
using Interviews = FWork.Service.InterviewService;

namespace FWork.API.Controllers;

[Route("api/v1/candidate/interviews")]
[Authorize(Policy = AuthConstants.CandidatePolicy)]
public sealed class CandidateInterviewsController(
    Interviews.IInterviewService interviewService) : ApiControllerBase
{
    [HttpPost("{interviewId:guid}/confirm")]
    public async Task<ActionResult<ApiResponse<Applications.Response.CandidateApplicationDetail>>> Confirm(
        Guid interviewId,
        CancellationToken ct)
        => Success(await interviewService.ConfirmAsync(AccountId, interviewId, ct));

    [HttpPost("{interviewId:guid}/request-reschedule")]
    public async Task<ActionResult<ApiResponse<Applications.Response.CandidateApplicationDetail>>> RequestReschedule(
        Guid interviewId,
        [FromBody] Interviews.Request.RequestRescheduleRequest request,
        CancellationToken ct)
        => Success(await interviewService.RequestRescheduleAsync(AccountId, interviewId, request, ct));
}
