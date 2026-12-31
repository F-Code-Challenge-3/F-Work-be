using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Cvs = FWork.Service.CvService;

namespace FWork.API.Controllers;

[Route("api/v1/candidate/cvs")]
[Authorize(Policy = AuthConstants.CandidatePolicy)]
public sealed class CandidateCvsController(Cvs.ICvService cvService) : ApiControllerBase
{
    // Well above the 5 MB limit of a CV, so a file that is too large gets an error on the file field instead of a dropped connection.
    private const long MaxUploadRequestBytes = 30 * 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadRequestBytes)]
    public async Task<ActionResult<ApiResponse<Cvs.Response.CvItem>>> Upload(
        [FromForm] string? name,
        IFormFile? file,
        CancellationToken ct)
    {
        var request = new Cvs.Request.UploadCvRequest
        {
            Name = name ?? string.Empty,
            FileSize = file?.Length ?? 0
        };

        await using var stream = file?.OpenReadStream() ?? Stream.Null;
        var result = await cvService.UploadAsync(AccountId, request, stream, ct);
        return SuccessCreated(result);
    }
}
