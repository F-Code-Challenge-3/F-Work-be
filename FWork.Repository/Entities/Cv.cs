namespace FWork.Repository.Entities;

public class Cv
{
    public Guid CvId { get; set; }
    public Guid AccountId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public int FileSize { get; set; }
    public string? TextContent { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public Account Account { get; set; } = null!;
    public ICollection<Application> Applications { get; set; } = [];
}
