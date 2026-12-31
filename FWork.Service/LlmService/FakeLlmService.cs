using FWork.Service.Exceptions;

namespace FWork.Service.LlmService;

/// <summary>Bản giả cho test và máy dev, không gọi LLM thật.</summary>
public sealed class FakeLlmService : ILlmService
{
    /// <summary>
    /// Nhận chỉ dẫn và dữ liệu như LLM thật nhận, trả về JSON.
    /// Test gán lại hàm này để soạn câu trả lời, ném lỗi hoặc xem nội dung đã gửi.
    /// </summary>
    public Func<string, string, string> Reply { get; set; } =
        (_, _) => throw new LlmException("Fake LLM has no reply.", "LLM_FAKE_NO_REPLY", isTransient: false);

    public Task<T> GenerateAsync<T>(string instructions, string data, CancellationToken ct)
        => Task.FromResult(LlmJson.Parse<T>(Reply(instructions, data)));
}
