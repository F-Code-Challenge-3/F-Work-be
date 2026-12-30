using System.Net;
using FWork.API.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FWork.Service.Test.Common;

public class ApiStartupTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string FrontendUrl = "https://fe.example.com";

    // Các test này không mở kết nối, nên không cần database thật.
    private readonly HttpClient client = factory
        .WithWebHostBuilder(host => host
            .UseSetting("ConnectionStrings:Default", "Host=localhost")
            .UseSetting("FrontendUrl", FrontendUrl)
            .UseSetting("Jwt:SecretKey", "0123456789abcdef0123456789abcdef0123456789abcdef"))
        .CreateClient();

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
