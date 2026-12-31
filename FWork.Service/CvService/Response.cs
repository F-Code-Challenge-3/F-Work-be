namespace FWork.Service.CvService;

public static class Response
{
    public sealed class CvItem
    {
        public Guid CvId { get; init; }
        public string Name { get; init; } = string.Empty;
        public int FileSize { get; init; }
        public bool HasText { get; init; }
        public DateTimeOffset UploadedAt { get; init; }
    }

    public sealed record CvFileResult(Stream Content, string FileName);
}
