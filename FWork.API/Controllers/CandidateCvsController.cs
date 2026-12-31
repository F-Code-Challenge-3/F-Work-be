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

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Cvs.Response.CvItem>>>> GetList(CancellationToken ct)
        => Success(await cvService.GetListAsync(AccountId, ct));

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

    [HttpPut("{cvId:guid}")]
    public async Task<ActionResult<ApiResponse<Cvs.Response.CvItem>>> Rename(
        Guid cvId,
        [FromBody] Cvs.Request.RenameCvRequest request,
        CancellationToken ct)
        => Success(await cvService.RenameAsync(AccountId, cvId, request, ct));

    [HttpDelete("{cvId:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> Delete(Guid cvId, CancellationToken ct)
    {
        await cvService.DeleteAsync(AccountId, cvId, ct);
        return Success();
    }

    [HttpGet("{cvId:guid}/file")]
    public async Task<IActionResult> Download(Guid cvId, CancellationToken ct)
    {
        var file = await cvService.OpenFileAsync(AccountId, cvId, ct);
        var header = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline");
        header.SetHttpFileName(file.FileName);
        Response.Headers.ContentDisposition = header.ToString();
        return File(file.Content, "application/pdf");
    }
}
