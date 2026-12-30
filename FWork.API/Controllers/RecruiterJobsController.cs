using FWork.API.Constants;
using FWork.API.Models;
using FWork.Repository.Enum;
using FWork.Service.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jobs = FWork.Service.JobService;

namespace FWork.API.Controllers;

[Route("api/v1/recruiter/jobs")]
[Authorize(Policy = AuthConstants.RecruiterPolicy)]
public sealed class RecruiterJobsController(Jobs.IJobService jobService) : ApiControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ApiResponse<Jobs.Response.ManagedJobDetail>>> CreateDraft(
        [FromBody] Jobs.Request.UpsertJobRequest request,
        CancellationToken ct)
        => SuccessCreated(await jobService.CreateDraftAsync(AccountId, request, ct));

    [HttpPut("{jobId:guid}")]
    public async Task<ActionResult<ApiResponse<Jobs.Response.ManagedJobDetail>>> Update(
        Guid jobId,
        [FromBody] Jobs.Request.UpsertJobRequest request,
        CancellationToken ct)
        => Success(await jobService.UpdateAsync(AccountId, jobId, request, ct));

    [HttpPost("{jobId:guid}/submit")]
    public async Task<ActionResult<ApiResponse<Jobs.Response.ManagedJobDetail>>> Submit(
        Guid jobId,
        CancellationToken ct)
        => Success(await jobService.SubmitAsync(AccountId, jobId, ct));

    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<Jobs.Response.RecruiterJobSummary>>>> GetList(
        [FromQuery] JobStatus? status,
        [FromQuery] int page = 1,
        CancellationToken ct = default)
        => Success(await jobService.GetRecruiterJobsAsync(AccountId, status, page, ct));

    [HttpGet("{jobId:guid}")]
    public async Task<ActionResult<ApiResponse<Jobs.Response.ManagedJobDetail>>> GetDetail(
        Guid jobId,
        CancellationToken ct)
        => Success(await jobService.GetRecruiterJobDetailAsync(AccountId, jobId, ct));

    [HttpPost("{jobId:guid}/close")]
    public async Task<ActionResult<ApiResponse<Jobs.Response.ManagedJobDetail>>> Close(
        Guid jobId,
        CancellationToken ct)
        => Success(await jobService.CloseAsync(AccountId, jobId, ct));

    [HttpPost("{jobId:guid}/copy")]
    public async Task<ActionResult<ApiResponse<Jobs.Response.ManagedJobDetail>>> Copy(
        Guid jobId,
        CancellationToken ct)
        => SuccessCreated(await jobService.CopyAsync(AccountId, jobId, ct));
}
