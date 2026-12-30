using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FWork.API.Controllers;
using FWork.API.Extensions;
using FWork.API.Models;
using FWork.Repository.Enum;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FWork.Service.Test.Common;

public class ApiStartupTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string FrontendUrl = "https://fe.example.com";

    // Các test này không mở kết nối, nên không cần database thật.
    private readonly HttpClient client = factory
        .WithWebHostBuilder(host => host
            .UseSetting("Jwt:SecretKey", "test-secret-key-with-at-least-32-characters")
            .UseSetting("ConnectionStrings:Default", "Host=localhost")
            .UseSetting("FrontendUrl", FrontendUrl)
            .UseSetting("Seed:Enabled", "false")
            .ConfigureServices(services => services.AddControllers().AddApplicationPart(typeof(ContractController).Assembly)))
        .CreateClient();

    [Fact]
    public async Task Json_trims_fields_and_collection_items_except_password()
    {
        var response = await client.PostAsJsonAsync("/contract", new
        {
            title = "  Job  ", password = "  secret  ", skills = new[] { " React " }, tags = new[] { " C# " }
        });
        var value = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal("Job", value.GetProperty("title").GetString());
        Assert.Equal("  secret  ", value.GetProperty("password").GetString());
        Assert.Equal("React", value.GetProperty("skills")[0].GetString());
        Assert.Equal("C#", value.GetProperty("tags")[0].GetString());
    }

    [Fact]
    public async Task Json_uses_upper_snake_case_and_utc_for_both_time_types()
    {
        const string instant = "2027-01-12T14:00:00+07:00";
        var response = await client.PostAsJsonAsync("/contract", new
        {
            status = "PENDING_REVIEW", workMode = "HYBRID", deadline = instant, createdAt = instant
        });
        var value = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("value");
        Assert.Equal("PENDING_REVIEW", value.GetProperty("status").GetString());
        Assert.Equal("HYBRID", value.GetProperty("workMode").GetString());
        Assert.Equal("2027-01-12T07:00:00Z", value.GetProperty("createdAt").GetString());
        Assert.Equal("2027-01-12T07:00:00Z", value.GetProperty("deadline").GetString());
    }

    [Theory]
    [InlineData("deadline")]
    [InlineData("createdAt")]
    public async Task Timestamps_without_a_time_zone_are_rejected(string field)
    {
        var response = await client.PostAsJsonAsync("/contract", new Dictionary<string, string>
        {
            [field] = "2027-01-12T14:00:00"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(field, Assert.Single(body.GetProperty("errors").EnumerateArray()).GetProperty("field").GetString());
    }

    [Theory]
    [InlineData("HYBRID, REMOTE")]
    [InlineData("UNKNOWN")]
    [InlineData(0)]
    public async Task Invalid_work_mode_returns_a_single_localized_field_error(object workMode)
    {
        var response = await client.PostAsJsonAsync("/contract", new { workMode });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
        var error = Assert.Single(body.GetProperty("errors").EnumerateArray());
        Assert.Equal("workMode", error.GetProperty("field").GetString());
        Assert.Equal("Dữ liệu không hợp lệ.", error.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Model_binding_does_not_echo_invalid_query_values()
    {
        var response = await client.PostAsJsonAsync("/contract?page=abc", new { });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var error = Assert.Single(body.GetProperty("errors").EnumerateArray());
        Assert.Equal("page", error.GetProperty("field").GetString());
        Assert.Equal("Dữ liệu không hợp lệ.", error.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("/missing", 404, "NOT_FOUND")]
    [InlineData("/contract/file", 405, "METHOD_NOT_ALLOWED")]
    [InlineData("/contract", 415, "UNSUPPORTED_MEDIA_TYPE")]
    public async Task Framework_errors_use_the_same_envelope(string path, int status, string code)
    {
        var response = await client.PostAsync(path, new StringContent("text"));
        Assert.Equal(status, (int)response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("isSuccess").GetBoolean());
        Assert.Equal(status, body.GetProperty("code").GetInt32());
        Assert.Equal(code, body.GetProperty("errorCode").GetString());
        Assert.NotEmpty(body.GetProperty("traceId").GetString()!);
    }

    [Fact]
    public async Task A_broken_download_must_not_complete_successfully()
    {
        using var response = await client.GetAsync("/contract/file", HttpCompletionOption.ResponseHeadersRead);
        await Assert.ThrowsAsync<HttpRequestException>(() => response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Swagger_document_opens()
    {
        var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(FrontendUrl, true)]
    [InlineData("https://example.com", false)]
    public async Task Only_the_frontend_can_send_cookies(string origin, bool isAllowed)
    {
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/refresh");
        preflight.Headers.Add("Origin", origin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await client.SendAsync(preflight);

        Assert.Equal(isAllowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Equal(isAllowed, response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Fact]
    public void Server_does_not_start_without_the_frontend_address()
    {
        // Builder rỗng, để appsettings.json riêng của từng máy không ảnh hưởng kết quả.
        var server = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Production" });

        var error = Assert.Throws<InvalidOperationException>(
            () => server.Services.AddFrontendCors(server.Configuration, server.Environment));
        Assert.Contains("FrontendUrl", error.Message);
    }
}

[Route("contract")]
public sealed class ContractController : ApiControllerBase
{
    public sealed record Payload(string? Title, string? Password, string[]? Skills, List<string>? Tags,
        JobStatus? Status, WorkMode? WorkMode, DateTimeOffset? Deadline, DateTime? CreatedAt);

    [HttpPost]
    public ActionResult<ApiResponse<Payload>> Echo(Payload request, int page = 1) => Success(request);

    [HttpGet("file")]
    public async Task Download()
    {
        await Response.WriteAsync("partial");
        await Response.Body.FlushAsync();
        throw new InvalidOperationException("Stream failed.");
    }
}
