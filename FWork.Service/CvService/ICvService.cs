namespace FWork.Service.CvService;

public interface ICvService
{
    Task<Response.CvItem> UploadAsync(
        Guid accountId,
        Request.UploadCvRequest request,
        Stream fileContent,
        CancellationToken ct);
}
