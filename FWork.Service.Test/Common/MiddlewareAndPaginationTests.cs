using System.Text.Json;
using FWork.API.Middleware;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FWork.Service.Test.Common;

public static class TestDbFactory
{
    public static AppDbContext CreateInMemory(string? name = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString("N"))
            .Options;
        return new AppDbContext(options);
    }
}

public sealed class MiddlewareAndPaginationTests
{
    [Fact]
    public void ToCamelCaseFieldPath_HandlesIndexedCollections()
    {
        Assert.Equal("experiences[0].endDate", ValidationHelper.ToCamelCaseFieldPath("Experiences[0].EndDate"));
        Assert.Equal("email", ValidationHelper.ToCamelCaseFieldPath("Email"));
        Assert.Equal("company.taxCode", ValidationHelper.ToCamelCaseFieldPath("Company.TaxCode"));
    }

    [Fact]
    public async Task GlobalExceptionHandler_MapsAppExceptionToEnvelope()
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new ConflictException("Duplicate", "ALREADY_APPLIED", [new FieldError("jobId", "Đã nộp rồi")]),
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(ctx);

        Assert.Equal(409, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        var root = doc.RootElement;
        Assert.False(root.GetProperty("isSuccess").GetBoolean());
        Assert.Equal(409, root.GetProperty("code").GetInt32());
        Assert.Equal("ALREADY_APPLIED", root.GetProperty("errorCode").GetString());
        Assert.Equal("jobId", root.GetProperty("errors")[0].GetProperty("field").GetString());
        Assert.EndsWith("Z", root.GetProperty("timestamp").GetString());
    }

    [Fact]
    public async Task GlobalExceptionHandler_SetsRetryAfterHeaderFor429()
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new TooManyRequestsException("Locked", "LOGIN_LOCKED", retryAfterSeconds: 420),
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(ctx);

        Assert.Equal(429, ctx.Response.StatusCode);
        Assert.Equal("420", ctx.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task LocalFileStorageService_HandlesTrailingSeparator_AndBlocksTraversal()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"fwork-storage-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var filePath = Path.Combine(tempDir, "sample.pdf");
        await File.WriteAllBytesAsync(filePath, "%PDF-1.4"u8.ToArray());

        try
        {
            var opts = Microsoft.Extensions.Options.Options.Create(new FWork.Service.FileStorageService.FileStorageOptions
            {
                BasePath = tempDir + Path.DirectorySeparatorChar
            });
            var storage = new FWork.Service.FileStorageService.LocalFileStorageService(opts);

            await using var stream = await storage.OpenReadAsync("sample.pdf", CancellationToken.None);
            Assert.NotNull(stream);

            var traversal = await storage.OpenReadAsync("../sample.pdf", CancellationToken.None);
            Assert.Null(traversal);

            var adsOrColon = await storage.OpenReadAsync("sample.pdf:zone", CancellationToken.None);
            Assert.Null(adsOrColon);

            var rooted = await storage.OpenReadAsync(filePath, CancellationToken.None);
            Assert.Null(rooted);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void JsonStringEnumConverter_RejectsIntegerValues_WhenDisabled()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false) }
        };

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<FWork.Service.InterviewService.Request.ScheduleInterviewRequest>(
                """{"mode": 99, "location": "HCM"}""",
                options));
    }

    [Fact]
    public async Task GlobalExceptionHandler_HidesInternalExceptionDetails()
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new InvalidOperationException("super-secret-db-password"),
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(ctx);

        Assert.Equal(500, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        var json = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
        Assert.Contains("INTERNAL_ERROR", json);
        Assert.DoesNotContain("super-secret-db-password", json);
    }

    [Fact]
    public async Task ToPagedResultAsync_ReturnsEmptyItemsWhenPageExceedsTotal()
    {
        await using var db = TestDbFactory.CreateInMemory();
        for (var i = 0; i < 3; i++)
        {
            db.Accounts.Add(new Account
            {
                AccountId = Guid.NewGuid(),
                Email = $"u{i}@example.com",
                PasswordHash = "hash",
                FullName = $"User {i}",
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        await db.SaveChangesAsync();

        var page1 = await db.Accounts.AsNoTracking().ToPagedResultAsync(1, 2, CancellationToken.None);
        Assert.Equal(3, page1.TotalItems);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);

        var page9 = await db.Accounts.AsNoTracking().ToPagedResultAsync(9, 2, CancellationToken.None);
        Assert.Empty(page9.Items);
        Assert.Equal(9, page9.Page);
    }
}
