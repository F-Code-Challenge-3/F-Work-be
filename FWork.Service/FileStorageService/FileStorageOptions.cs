namespace FWork.Service.FileStorageService;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";
    public static string DefaultBasePath => Path.Combine(AppContext.BaseDirectory, "private-storage");

    public string BasePath { get; set; } = DefaultBasePath;
}
