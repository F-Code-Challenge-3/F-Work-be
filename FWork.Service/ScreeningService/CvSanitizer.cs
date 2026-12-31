namespace FWork.Service.ScreeningService;

public static class CvSanitizer
{
    /// <summary>
    /// Detects prompt injection on the original CV text first (so commands cannot hide behind masked segments),
    /// then masks all PII fields before sending to an LLM (BR-035, BR-036).
    /// </summary>
    public static SanitizedCv Sanitize(string cvText, string? candidateFullName = null)
    {
        var hasSuspiciousContent = PromptInjectionDetector.HasSuspiciousContent(cvText);
        var maskedText = CvPiiMasker.Mask(cvText, candidateFullName);
        return new SanitizedCv(maskedText, hasSuspiciousContent);
    }
}
