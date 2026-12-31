using Microsoft.Extensions.Options;

namespace FWork.Service.FileStorageService;

public sealed class LocalFileStorageService(IOptions<FileStorageOptions> options) : IFileStorageService
{
    private readonly string _basePath = Path.TrimEndingDirectorySeparator(
        Path.GetFullPath(
            string.IsNullOrWhiteSpace(options.Value.BasePath)
                ? FileStorageOptions.DefaultBasePath
                : options.Value.BasePath));

    public async Task<string> SaveAsync(Stream content, CancellationToken ct)
    {
        Directory.CreateDirectory(_basePath);

        var storageKey = $"{Guid.NewGuid():N}.pdf";
        var fullPath = ResolveSafePath(storageKey)
            ?? throw new InvalidOperationException("Failed to resolve private storage path.");

        try
        {
            await using var destination = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true);
            await content.CopyToAsync(destination, ct);
            return storageKey;
        }
        catch
        {
            TryDeleteFile(fullPath);
            throw;
        }
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (fullPath is null || !File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            useAsync: true);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (fullPath is not null)
        {
            TryDeleteFile(fullPath);
        }

        return Task.CompletedTask;
    }

    private string? ResolveSafePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey)
            || Path.IsPathRooted(storageKey)
            || storageKey.Contains("..", StringComparison.Ordinal)
            || storageKey.Contains(':', StringComparison.Ordinal)
            || storageKey.Contains(Path.DirectorySeparatorChar)
            || storageKey.Contains(Path.AltDirectorySeparatorChar)
            || storageKey.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return null;
        }

        var prefix = Path.EndsInDirectorySeparator(_basePath)
            ? _basePath
            : _basePath + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(_basePath, storageKey));
        return fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? fullPath : null;
    }

    private static void TryDeleteFile(string fullPath)
    {
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }
}
