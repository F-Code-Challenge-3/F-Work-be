namespace FWork.Service.FileStorageService;

public interface IFileStorageService
{
    Task<string> SaveAsync(Stream content, CancellationToken ct);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct);
    Task DeleteAsync(string storageKey, CancellationToken ct);
}
