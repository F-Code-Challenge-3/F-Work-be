namespace FWork.Service.CvService;

public interface ICvService
{
    Task<IReadOnlyList<Response.CvItem>> GetListAsync(Guid accountId, CancellationToken ct);
    Task<Response.CvItem> UploadAsync(
        Guid accountId,
        Request.UploadCvRequest request,
        Stream fileContent,
        CancellationToken ct);
    Task<Response.CvItem> RenameAsync(
        Guid accountId,
        Guid cvId,
        Request.RenameCvRequest request,
        CancellationToken ct);
    Task DeleteAsync(Guid accountId, Guid cvId, CancellationToken ct);
    Task<Response.CvFileResult> OpenFileAsync(Guid accountId, Guid cvId, CancellationToken ct);
}
