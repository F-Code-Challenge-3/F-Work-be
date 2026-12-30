using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using FWork.API.Middleware;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FWork.Service.Test.Common;

public sealed class MiddlewareAndPaginationTests
{
    private sealed class TestItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class TestPagedDbContext(DbContextOptions<TestPagedDbContext> options) : DbContext(options)
    {
        public DbSet<TestItem> Items => Set<TestItem>();
    }

    private static TestPagedDbContext CreateTestDb()
    {
        var options = new DbContextOptionsBuilder<TestPagedDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new TestPagedDbContext(options);
    }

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
    public async Task GlobalExceptionHandler_MapsValidationExceptionTo400CamelCaseFields()
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new ValidationException([new ValidationFailure("Experiences[0].EndDate", "Ngày không hợp lệ.")]),
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(ctx);

        Assert.Equal(400, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        var root = doc.RootElement;
        Assert.Equal("VALIDATION_FAILED", root.GetProperty("errorCode").GetString());
        Assert.Equal("experiences[0].endDate", root.GetProperty("errors")[0].GetProperty("field").GetString());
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
    public async Task GlobalExceptionHandler_KeepsTheStatusOfARejectedBody()
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge),
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(ctx);

        Assert.Equal(413, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        Assert.Equal("HTTP_413", doc.RootElement.GetProperty("errorCode").GetString());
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
    public async Task ToPagedResultAsync_ReturnsExpectedPagesAndEmptyBeyondTotal()
    {
        await using var db = CreateTestDb();
        for (var i = 1; i <= 3; i++)
        {
            db.Items.Add(new TestItem { Id = i, Name = $"Item {i}" });
        }
        await db.SaveChangesAsync();

        var page1 = await db.Items.AsNoTracking().OrderBy(x => x.Id).ToPagedResultAsync(1, 2, CancellationToken.None);
        Assert.Equal(3, page1.TotalItems);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.PageSize);
        Assert.Equal(2, page1.Items.Count);

        var page9 = await db.Items.AsNoTracking().OrderBy(x => x.Id).ToPagedResultAsync(9, 2, CancellationToken.None);
        Assert.Empty(page9.Items);
        Assert.Equal(9, page9.Page);
    }
}
