using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Applications = FWork.Service.ApplicationService;
using Interviews = FWork.Service.InterviewService;

namespace FWork.API.Controllers;

[Route("api/v1/recruiter/interviews")]
[Authorize(Policy = AuthConstants.RecruiterPolicy)]
public sealed class RecruiterInterviewsController(
    Interviews.IInterviewService interviewService) : ApiControllerBase
{
    [HttpPut("{interviewId:guid}")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> Reschedule(
        Guid interviewId,
        [FromBody] Interviews.Request.ScheduleInterviewRequest request,
        CancellationToken ct)
        => Success(await interviewService.RescheduleAsync(AccountId, interviewId, request, ct));

    [HttpPut("{interviewId:guid}/feedback")]
    public async Task<ActionResult<ApiResponse<Applications.Response.RecruiterApplicationDetail>>> UpdateFeedback(
        Guid interviewId,
        [FromBody] Interviews.Request.FeedbackRequest request,
        CancellationToken ct)
        => Success(await interviewService.UpdateFeedbackAsync(AccountId, interviewId, request, ct));
}
