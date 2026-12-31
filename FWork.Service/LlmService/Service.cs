using FWork.Service.Exceptions;
using Google.GenAI;
using Google.GenAI.Interactions.Models.Interactions;
using Google.GenAI.Interactions.Models.Requests;
using Google.GenAI.Interactions.Utils.Retries;
using Microsoft.Extensions.Options;

namespace FWork.Service.LlmService;

/// <summary>Bản thật, gọi Google Gemini.</summary>
public sealed class Service(Client client, IOptions<LlmOptions> options) : ILlmService
{
    // Mặc định thư viện tự gọi lại khi lỗi và tự gọi tiếp khi câu trả lời quá dài.
    private static readonly CreateInteractionOptions CallOnce = new()
    {
        RetryConfig = new RetryConfig(RetryConfig.RetryStrategy.NONE),
        AutomaticContinuation = false
    };

    public async Task<T> GenerateAsync<T>(string instructions, string data, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));

        // Không đính kèm lỗi gốc ở cả hai chỗ bắt lỗi: nó giữ nguyên request, trong đó có CV và API key.
        try
        {
            var response = await client.Interactions.CreateAsync(new CreateModelInteraction
            {
                Model = options.Value.Model,
                SystemInstruction = instructions,
                Input = InteractionsInput.CreateStr(data),
                ResponseFormat = CreateModelInteractionResponseFormat.CreateResponseFormat(
                    ResponseFormat.CreateTextResponseFormat(new TextResponseFormat
                    {
                        MimeType = TextResponseFormatMimeType.ApplicationJson,
                        Schema = LlmJson.Schema<T>()
                    })),
                Store = false // Mặc định Google lưu lại nội dung đã gửi.
            }, CallOnce, timeout.Token);

            var answer = response.Interaction;
            return LlmJson.Parse<T>(answer?.Status == InteractionStatus.Completed ? answer.OutputText ?? "" : "");
        }
        catch (HttpRequestException error)
        {
            var status = (error as ApiException)?.StatusCode ?? 0; // 0: chưa nhận được phản hồi.
            throw status is >= 400 and < 500 and not (408 or 409 or 429)
                ? new LlmException($"LLM rejected the request, status {status}.", "LLM_REJECTED", isTransient: false)
                : new LlmException($"LLM is unavailable, status {status}.", "LLM_UNAVAILABLE", isTransient: true);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new LlmException("LLM did not answer in time.", "LLM_TIMEOUT", isTransient: true);
        }
    }
}
