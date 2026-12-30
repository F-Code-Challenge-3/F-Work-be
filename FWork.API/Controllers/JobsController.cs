using FWork.API.Models;
using FWork.Service.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jobs = FWork.Service.JobService;

namespace FWork.API.Controllers;

[Route("api/v1/jobs")]
[AllowAnonymous]
public sealed class JobsController(Jobs.IJobService jobService) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<Jobs.Response.PublicJobSummary>>>> Search(
        [FromQuery] Jobs.Request.PublicJobQuery query,
        CancellationToken ct)
        => Success(await jobService.SearchPublicAsync(query, ct));

    [HttpGet("{jobId:guid}")]
    public async Task<ActionResult<ApiResponse<Jobs.Response.PublicJobDetail>>> GetDetail(
        Guid jobId,
        CancellationToken ct)
        => Success(await jobService.GetPublicDetailAsync(jobId, ct));
}
