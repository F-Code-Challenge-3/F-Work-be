namespace FWork.Service.CvService;

public static class Request
{
    public sealed class UploadCvRequest
    {
        public string Name { get; set; } = string.Empty;
        public long FileSize { get; set; }
    }

    public sealed class RenameCvRequest
    {
        public string Name { get; set; } = string.Empty;
    }
}
