namespace FWork.Service.LlmService;

public sealed class LlmOptions
{
    public const string SectionName = "Llm";
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    public int TimeoutSeconds { get; set; } = 120;
}
