using FWork.API.Constants;
using FWork.API.Models;
using FWork.Repository.Enum;
using FWork.Service.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jobs = FWork.Service.JobService;

namespace FWork.API.Controllers;

[Route("api/v1/admin/jobs")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
public sealed class AdminJobsController(Jobs.IJobService jobService) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<Jobs.Response.AdminJobSummary>>>> GetList(
        [FromQuery] JobStatus? status,
        [FromQuery] int page = 1,
        CancellationToken ct = default)
        => Success(await jobService.GetAdminJobsAsync(status, page, ct));

    [HttpGet("{jobId:guid}")]
    public async Task<ActionResult<ApiResponse<Jobs.Response.ManagedJobDetail>>> GetDetail(
        Guid jobId,
        CancellationToken ct)
        => Success(await jobService.GetAdminJobDetailAsync(jobId, ct));

    [HttpPost("{jobId:guid}/approve")]
    public async Task<ActionResult<ApiResponse<object?>>> Approve(
        Guid jobId,
        CancellationToken ct)
    {
        await jobService.ApproveAsync(AccountId, jobId, ct);
        return Success();
    }

    [HttpPost("{jobId:guid}/reject")]
    public async Task<ActionResult<ApiResponse<object?>>> Reject(
        Guid jobId,
        [FromBody] Jobs.Request.RejectJobRequest request,
        CancellationToken ct)
    {
        await jobService.RejectAsync(AccountId, jobId, request, ct);
        return Success();
    }
}
