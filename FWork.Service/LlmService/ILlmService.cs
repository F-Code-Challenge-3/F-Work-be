using FWork.Service.Exceptions;

namespace FWork.Service.LlmService;

public interface ILlmService
{
    /// <summary>
    /// Gọi LLM một lần, câu trả lời phải là JSON đúng khuôn <typeparamref name="T"/>.
    /// Hàm này không tự thử lại, worker dựa vào <see cref="LlmException.IsTransient"/> để quyết định (BR-038).
    /// </summary>
    /// <param name="instructions">Chỉ dẫn do nhóm viết. Không ghép nội dung CV vào đây.</param>
    /// <param name="data">Nội dung không tin được như CV, tin tuyển dụng. Được gửi trong khối riêng (BR-036).</param>
    /// <param name="ct">Người gọi hủy. LLM trả lời quá lâu thì ném <see cref="LlmException"/>, không ném lỗi hủy.</param>
    /// <exception cref="LlmException">Gọi lỗi, quá thời gian chờ hoặc câu trả lời sai khuôn.</exception>
    Task<T> GenerateAsync<T>(string instructions, string data, CancellationToken ct);
}
