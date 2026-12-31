using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FWork.Service.Exceptions;
using FWork.Service.LlmService;
using Google.GenAI;
using Microsoft.Extensions.Options;
using GeminiService = FWork.Service.LlmService.Service;

namespace FWork.Service.Test.Llm;

public sealed class GeminiServiceTests
{
    private const string Instructions = "Đánh giá CV";
    private const string Cv = "Nội dung CV";
    private const string ApiKey = "test-key";
    private const string GoodAnswer =
        """{"summary":"Tóm tắt","items":[{"verdict":"NOT_MENTIONED","previous":null,"others":[],"question":null,"quotes":["React"]}]}""";

    private enum Verdict { EvidenceFound, NotMentioned }

    private sealed class Answer
    {
        public string Summary { get; init; } = string.Empty;
        public IReadOnlyList<Item> Items { get; init; } = [];
    }

    private sealed class Item
    {
        public Verdict Verdict { get; init; }
        public Verdict? Previous { get; init; }
        public IReadOnlyList<Verdict> Others { get; init; } = [];
        public string? Question { get; init; }
        public IReadOnlyList<string> Quotes { get; init; } = [];
    }

    private readonly FakeGemini gemini = new();
    private int timeoutSeconds = 60; // Rộng để máy chậm không làm đỏ oan, chỉ test quá giờ mới rút ngắn.

    [Fact]
    public async Task Good_answer_is_returned_as_the_wanted_type()
    {
        gemini.Reply = _ => Json(200, Interaction("completed", GoodAnswer));

        var answer = await Ask();

        Assert.Equal("Tóm tắt", answer.Summary);
        var item = Assert.Single(answer.Items);
        Assert.Equal(Verdict.NotMentioned, item.Verdict);
        Assert.Equal("React", Assert.Single(item.Quotes));
    }

    [Fact]
    public async Task Cv_is_sent_apart_from_the_instructions_and_google_is_told_not_to_keep_it()
    {
        gemini.Reply = _ => Json(200, Interaction("completed", GoodAnswer));

        await Ask();

        var sent = Assert.Single(gemini.Sent);
        Assert.Equal("test-model", (string?)sent["model"]);
        Assert.Equal(Instructions, (string?)sent["system_instruction"]);
        Assert.Equal(Cv, (string?)sent["input"]);
        Assert.False((bool?)sent["store"]);
        Assert.Null(sent["tools"]);
    }

    [Fact]
    public async Task Request_describes_the_wanted_json()
    {
        gemini.Reply = _ => Json(200, Interaction("completed", GoodAnswer));

        await Ask();

        var format = Assert.Single(gemini.Sent)["response_format"]!;
        Assert.Equal("application/json", (string?)format["mime_type"]);
        AssertJson("""
            {
              "type": "object",
              "properties": {
                "summary": { "type": "string" },
                "items": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "verdict": { "type": "string", "enum": ["EVIDENCE_FOUND", "NOT_MENTIONED"] },
                      "previous": { "type": ["string", "null"], "enum": ["EVIDENCE_FOUND", "NOT_MENTIONED", null] },
                      "others": { "type": "array", "items": { "type": "string", "enum": ["EVIDENCE_FOUND", "NOT_MENTIONED"] } },
                      "question": { "type": ["string", "null"] },
                      "quotes": { "type": "array", "items": { "type": "string" } }
                    },
                    "required": ["verdict", "previous", "others", "question", "quotes"],
                    "additionalProperties": false
                  }
                }
              },
              "required": ["summary", "items"],
              "additionalProperties": false
            }
            """, format["schema"]);
    }

    [Theory]
    [InlineData("completed", """{"summary":"A"}""")]
    [InlineData("completed", "")]
    [InlineData("incomplete", GoodAnswer)]
    [InlineData("failed", GoodAnswer)]
    [InlineData("requires_continuation", GoodAnswer)] // Dài quá mức một lần gọi, không tự gọi tiếp.
    public async Task Unfinished_or_wrong_answer_is_an_error_to_retry(string status, string text)
    {
        gemini.Reply = _ => Json(200, Interaction(status, text));

        await AssertFails("LLM_OUTPUT_INVALID", isTransient: true);
    }

    [Theory]
    [InlineData(408)]
    [InlineData(409)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(504)]
    public async Task Busy_or_broken_provider_is_an_error_to_retry(int status)
    {
        gemini.Reply = _ => Json(status, ErrorWithTheCv);

        await AssertFails("LLM_UNAVAILABLE", isTransient: true);
    }

    [Theory]
    [InlineData(400)] // Sai API key, request sai
    [InlineData(401)]
    [InlineData(402)] // Hết tiền
    [InlineData(403)]
    [InlineData(404)] // Sai tên model
    public async Task Rejected_request_is_not_retried(int status)
    {
        gemini.Reply = _ => Json(status, ErrorWithTheCv);

        await AssertFails("LLM_REJECTED", isTransient: false);
    }

    [Fact]
    public async Task Lost_connection_is_an_error_to_retry()
    {
        gemini.Reply = _ => throw new HttpRequestException(Cv);

        await AssertFails("LLM_UNAVAILABLE", isTransient: true);
    }

    [Fact]
    public async Task Page_of_a_proxy_in_place_of_the_answer_is_an_error_to_retry()
    {
        gemini.Reply = _ => Task.FromResult(new HttpResponseMessage { Content = new StringContent(Cv, Encoding.UTF8, "text/html") });

        await AssertFails("LLM_UNAVAILABLE", isTransient: true);
    }

    [Fact]
    public async Task Slow_answer_is_an_error_to_retry()
    {
        gemini.Reply = Never;
        timeoutSeconds = 1;

        await AssertFails("LLM_TIMEOUT", isTransient: true);
    }

    [Fact]
    public async Task Caller_can_cancel()
    {
        using var caller = new CancellationTokenSource();
        gemini.Reply = ct => { caller.Cancel(); return Never(ct); };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ask(caller.Token));
    }

    private const string ErrorWithTheCv = $$$"""{"error":{"code":"some_code","message":"{{{Cv}}}"}}""";

    private Task<Answer> Ask(CancellationToken ct = default)
    {
        var client = new Client(apiKey: ApiKey, clientOptions: new() { HttpClientFactory = () => new HttpClient(gemini) });
        var options = Options.Create(new LlmOptions { Model = "test-model", TimeoutSeconds = timeoutSeconds });
        return new GeminiService(client, options).GenerateAsync<Answer>(Instructions, Cv, ct);
    }

    private async Task AssertFails(string errorCode, bool isTransient)
    {
        var error = await Assert.ThrowsAsync<LlmException>(() => Ask());

        Assert.Equal((errorCode, isTransient), (error.ErrorCode, error.IsTransient));
        Assert.Single(gemini.Sent); // Worker lo việc thử lại, thư viện không được tự gọi thêm.
        Assert.DoesNotContain(Cv, error.ToString());
        Assert.DoesNotContain(ApiKey, error.ToString());
    }

    private static void AssertJson(string expected, JsonNode? actual)
        => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), actual?.ToJsonString());

    private static async Task<HttpResponseMessage> Never(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException();
    }

    private static Task<HttpResponseMessage> Json(int status, string body)
        => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });

    private static string Interaction(string status, string text) => new JsonObject
    {
        ["id"] = "interaction-1",
        ["status"] = status,
        ["created"] = "2026-12-31T00:00:00Z",
        ["updated"] = "2026-12-31T00:00:00Z",
        ["continuation_token"] = status == "requires_continuation" ? "token" : null,
        ["steps"] = new JsonArray(
            new JsonObject { ["type"] = "thought", ["signature"] = "signature" },
            new JsonObject
            {
                ["type"] = "model_output",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text })
            })
    }.ToJsonString();

    // Đứng thay máy chủ của Google: thư viện chạy thật nhưng không ra mạng.
    private sealed class FakeGemini : HttpMessageHandler
    {
        public Func<CancellationToken, Task<HttpResponseMessage>> Reply { get; set; } = Never;
        public List<JsonNode> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!);
            return await Reply(ct);
        }
    }
}
