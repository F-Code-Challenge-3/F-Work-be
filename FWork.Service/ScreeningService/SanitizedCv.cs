namespace FWork.Service.ScreeningService;

public sealed record SanitizedCv(string MaskedText, bool HasSuspiciousContent);
