using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Applications = FWork.Service.ApplicationService;
using Interviews = FWork.Service.InterviewService;

namespace FWork.API.Controllers;

[Route("api/v1/recruiter")]
[Authorize(Policy = AuthConstants.RecruiterPolicy)]
public sealed class RecruiterApplicationsController(
    Applications.IApplicationService applicationService,
    Interviews.IInterviewService interviewService) : ApiControllerBase
{
    [HttpPost("applications/{applicationId:guid}/start-screening")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> StartScreening(
        Guid applicationId,
        CancellationToken ct)
        => Success(await applicationService.StartScreeningAsync(AccountId, applicationId, ct));

    [HttpPut("applications/{applicationId:guid}/note")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> UpdateNote(
        Guid applicationId,
        [FromBody] Applications.Request.UpdateInternalNoteRequest request,
        CancellationToken ct)
        => Success(await applicationService.UpdateInternalNoteAsync(AccountId, applicationId, request, ct));

    [HttpPost("applications/{applicationId:guid}/reject")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> Reject(
        Guid applicationId,
        [FromBody] Applications.Request.RejectApplicationRequest request,
        CancellationToken ct)
        => Success(await applicationService.RejectAsync(AccountId, applicationId, request, ct));

    [HttpPost("applications/{applicationId:guid}/interviews")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> ScheduleInterview(
        Guid applicationId,
        [FromBody] Interviews.Request.ScheduleInterviewRequest request,
        CancellationToken ct)
        => SuccessCreated(await interviewService.ScheduleAsync(AccountId, applicationId, request, ct));

    [HttpPost("applications/{applicationId:guid}/offer")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> SendOffer(
        Guid applicationId,
        [FromBody] Applications.Request.SendOfferRequest request,
        CancellationToken ct)
        => SuccessCreated(await applicationService.SendOfferAsync(AccountId, applicationId, request, ct));

    [HttpPost("applications/{applicationId:guid}/offer/withdraw")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> WithdrawOffer(
        Guid applicationId,
        [FromBody] Applications.Request.WithdrawOfferRequest request,
        CancellationToken ct)
        => Success(await applicationService.WithdrawOfferAsync(AccountId, applicationId, request, ct));
}
