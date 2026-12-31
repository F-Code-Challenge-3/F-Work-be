using FWork.API.Extensions;
using FWork.Service.Exceptions;
using FWork.Service.LlmService;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using GeminiService = FWork.Service.LlmService.Service;

namespace FWork.Service.Test.Llm;

public sealed class LlmServiceTests
{
    private enum Verdict { EVIDENCE_FOUND, NOT_MENTIONED }

    // Viết theo kiểu DTO của nhóm: trường nào cũng có sẵn giá trị mặc định.
    private sealed class Answer
    {
        public string Summary { get; init; } = string.Empty;
        public string? Question { get; init; }
        public IReadOnlyList<Item> Items { get; init; } = [];
    }

    private sealed class Item
    {
        public Verdict Verdict { get; init; }
        public IReadOnlyList<string> Quotes { get; init; } = [];
    }

    [Fact]
    public async Task Reply_with_the_right_shape_is_returned_as_that_type()
    {
        var llm = new FakeLlmService
        {
            Reply = (_, _) => """{"summary":"Tóm tắt","question":null,"items":[{"verdict":"NOT_MENTIONED","quotes":["React"]}]}"""
        };

        var answer = await llm.GenerateAsync<Answer>("", "", CancellationToken.None);

        Assert.Equal("Tóm tắt", answer.Summary);
        Assert.Null(answer.Question);
        var item = Assert.Single(answer.Items);
        Assert.Equal(Verdict.NOT_MENTIONED, item.Verdict);
        Assert.Equal("React", Assert.Single(item.Quotes));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("Đây là kết quả")]
    [InlineData("""```json {"summary":"A","question":null,"items":[]} ```""")]
    [InlineData("""{"summary":"A","question":null,"items":[""")] // Bị cắt giữa chừng
    [InlineData("""{"summary":"A","question":null}""")] // Thiếu trường
    [InlineData("""{"summary":"A","items":[]}""")] // Trường được để null cũng phải có mặt
    [InlineData("""{"summary":"A","question":null,"items":[{"quotes":[]}]}""")]
    [InlineData("""{"summary":"A","question":null,"items":[],"score":95}""")] // Thừa trường
    [InlineData("""{"summary":null,"question":null,"items":[]}""")]
    [InlineData("""{"summary":5,"question":null,"items":[]}""")]
    [InlineData("""{"summary":"A","question":null,"items":[{"verdict":"FAILED","quotes":[]}]}""")]
    [InlineData("""{"summary":"A","question":null,"items":[{"verdict":"EVIDENCE_FOUND, NOT_MENTIONED","quotes":[]}]}""")]
    [InlineData("""{"summary":"A","question":null,"items":[{"verdict":1,"quotes":[]}]}""")]
    public async Task Reply_with_the_wrong_shape_is_an_error_to_retry(string reply)
    {
        var llm = new FakeLlmService { Reply = (_, _) => reply };

        var error = await Assert.ThrowsAsync<LlmException>(
            () => llm.GenerateAsync<Answer>("", "", CancellationToken.None));

        Assert.True(error.IsTransient);
        Assert.Equal("LLM_OUTPUT_INVALID", error.ErrorCode);
    }

    [Fact]
    public async Task Error_does_not_repeat_what_the_llm_wrote()
    {
        // LLM có thể chép số điện thoại trong CV vào đúng chỗ tên trường.
        var llm = new FakeLlmService { Reply = (_, _) => """{"0900000000":1}""" };

        var error = await Assert.ThrowsAsync<LlmException>(
            () => llm.GenerateAsync<Answer>("", "", CancellationToken.None));

        Assert.DoesNotContain("0900000000", error.ToString());
    }

    [Fact]
    public async Task Fake_shows_what_was_sent_and_can_fail_on_purpose()
    {
        (string Instructions, string Data) sent = default;
        var outage = new LlmException("LLM is unavailable.", "LLM_UNAVAILABLE", isTransient: true);
        var llm = new FakeLlmService
        {
            Reply = (instructions, data) =>
            {
                sent = (instructions, data);
                throw outage;
            }
        };

        var error = await Assert.ThrowsAsync<LlmException>(
            () => llm.GenerateAsync<Answer>("Đánh giá CV", "Nội dung CV", CancellationToken.None));

        Assert.Same(outage, error);
        Assert.Equal(("Đánh giá CV", "Nội dung CV"), sent);
    }

    [Fact]
    public async Task Fake_without_a_reply_fails_without_retry()
    {
        var error = await Assert.ThrowsAsync<LlmException>(
            () => new FakeLlmService().GenerateAsync<Answer>("", "", CancellationToken.None));

        Assert.False(error.IsTransient);
    }

    [Theory]
    [InlineData("Development", null)]
    [InlineData("Production", "Fake")]
    public void Fake_is_the_default_only_on_a_dev_machine(string environment, string? provider)
    {
        var app = BuilderWith(environment, provider);

        app.Services.AddLlmModule(app.Configuration, app.Environment);

        Assert.IsType<FakeLlmService>(app.Services.BuildServiceProvider().GetRequiredService<ILlmService>());
    }

    [Fact]
    public void Gemini_replaces_the_fake_by_configuration_alone()
    {
        var app = BuilderWith("Production", "Gemini");
        app.Configuration["Llm:ApiKey"] = "test-key";
        app.Configuration["Llm:Model"] = "test-model";

        app.Services.AddLlmModule(app.Configuration, app.Environment);

        var services = app.Services.BuildServiceProvider();
        Assert.IsType<GeminiService>(services.GetRequiredService<ILlmService>());
        Assert.Equal("test-model", services.GetRequiredService<IOptions<LlmOptions>>().Value.Model);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Api_does_not_start_with_gemini_and_no_api_key(string? apiKey)
    {
        var app = BuilderWith("Development", "Gemini");
        app.Configuration["Llm:ApiKey"] = apiKey;

        var error = Assert.Throws<InvalidOperationException>(
            () => app.Services.AddLlmModule(app.Configuration, app.Environment));

        Assert.Contains("Llm:ApiKey", error.Message);
    }

    [Theory]
    [InlineData("Production", null)]
    [InlineData("Development", "Unknown")]
    public void Api_does_not_start_when_the_provider_is_missing_or_unknown(string environment, string? provider)
    {
        var app = BuilderWith(environment, provider);

        var error = Assert.Throws<InvalidOperationException>(
            () => app.Services.AddLlmModule(app.Configuration, app.Environment));

        Assert.Contains("Llm:Provider", error.Message);
    }

    [Fact]
    public void Api_registers_the_chosen_provider()
    {
        using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString("N"))
            .UseSetting("ConnectionStrings:Default", "Host=localhost")
            .UseSetting("Seed:Enabled", "false")
            .UseSetting("Llm:Provider", "Fake"));

        Assert.IsType<FakeLlmService>(api.Services.GetService<ILlmService>());
    }

    // Builder rỗng, để appsettings.json riêng của từng máy không ảnh hưởng kết quả.
    private static WebApplicationBuilder BuilderWith(string environment, string? provider)
    {
        var app = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = environment });
        if (provider is not null) app.Configuration["Llm:Provider"] = provider;
        return app;
    }
}
