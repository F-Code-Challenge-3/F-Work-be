using Microsoft.Extensions.Options;

namespace FWork.Service.FileStorageService;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";
    public string BasePath { get; set; } = Path.Combine(AppContext.BaseDirectory, "private-storage");
}

public interface IFileStorageService
{
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct);
}

public sealed class LocalFileStorageService(IOptions<FileStorageOptions> options) : IFileStorageService
{
    private readonly string _basePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Value.BasePath));

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(storageKey)
            || Path.IsPathRooted(storageKey)
            || storageKey.Contains("..", StringComparison.Ordinal)
            || storageKey.Contains(':', StringComparison.Ordinal)
            || storageKey.Contains(Path.DirectorySeparatorChar)
            || storageKey.Contains(Path.AltDirectorySeparatorChar)
            || storageKey.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return Task.FromResult<Stream?>(null);
        }

        var prefix = Path.EndsInDirectorySeparator(_basePath)
            ? _basePath
            : _basePath + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(_basePath, storageKey));
        if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return Task.FromResult<Stream?>(stream);
    }
}
