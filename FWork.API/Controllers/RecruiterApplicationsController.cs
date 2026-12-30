using FWork.API.Constants;
using FWork.API.Models;
using FWork.Repository.Enum;
using FWork.Service.Common;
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
    [HttpGet("jobs/{jobId:guid}/applications")]
    public async Task<ActionResult<ApiResponse<PagedResult<Applications.Response.RecruiterApplicationSummary>>>> GetJobApplications(
        Guid jobId,
        [FromQuery] ApplicationStatus? status,
        [FromQuery] int page = 1,
        CancellationToken ct = default)
        => Success(await applicationService.GetRecruiterJobApplicationsAsync(AccountId, jobId, status, page, ct));

    [HttpGet("applications/{applicationId:guid}")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> GetDetail(
        Guid applicationId,
        CancellationToken ct)
        => Success(await applicationService.GetRecruiterDetailAsync(AccountId, applicationId, ct));

    [HttpGet("applications/{applicationId:guid}/cv")]
    public async Task<IActionResult> DownloadCv(
        Guid applicationId,
        CancellationToken ct)
    {
        var result = await applicationService.DownloadRecruiterCvAsync(AccountId, applicationId, ct);
        return File(result.Content, "application/pdf", result.FileName);
    }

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
        => Success(await applicationService.SendOfferAsync(AccountId, applicationId, request, ct));

    [HttpPost("applications/{applicationId:guid}/offer/withdraw")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> WithdrawOffer(
        Guid applicationId,
        [FromBody] Applications.Request.WithdrawOfferRequest request,
        CancellationToken ct)
        => Success(await applicationService.WithdrawOfferAsync(AccountId, applicationId, request, ct));
}
