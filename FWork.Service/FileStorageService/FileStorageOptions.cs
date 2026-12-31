namespace FWork.Service.FileStorageService;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";
    public string BasePath { get; set; } = Path.Combine(AppContext.BaseDirectory, "private-storage");
}
