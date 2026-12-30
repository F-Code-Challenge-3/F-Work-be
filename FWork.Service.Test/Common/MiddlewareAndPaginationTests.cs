using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using FluentValidation;
using FluentValidation.Results;
using FWork.API.Filters;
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

    private enum SampleStatus
    {
        PendingReview,
        Approved
    }

    private sealed class SamplePayload
    {
        public string Title { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public SampleStatus Status { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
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

    [Fact]
    public void JsonConverters_TrimStringsExceptPassword_FormatUtcZ_AndRejectIntegerEnums()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Converters =
            {
                new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false),
                new UtcDateTimeOffsetJsonConverter()
            }
        };
        var trimmingConverter = new TrimmingStringJsonConverter();
        options.TypeInfoResolverChain.Insert(0, new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                typeInfo =>
                {
                    if (typeInfo.Kind != JsonTypeInfoKind.Object) return;
                    foreach (var prop in typeInfo.Properties)
                    {
                        if (prop.PropertyType == typeof(string)
                            && !string.Equals(prop.Name, "password", StringComparison.OrdinalIgnoreCase))
                        {
                            prop.CustomConverter = trimmingConverter;
                        }
                    }
                }
            }
        });

        var parsed = JsonSerializer.Deserialize<SamplePayload>(
            """{"title":"  Hello  ","password":"  secret  ","status":"PENDING_REVIEW","createdAt":"2027-01-12T14:00:00+07:00"}""",
            options)!;

        Assert.Equal("Hello", parsed.Title);
        Assert.Equal("  secret  ", parsed.Password);
        Assert.Equal(SampleStatus.PendingReview, parsed.Status);
        Assert.Equal(TimeSpan.Zero, parsed.CreatedAt.Offset);

        var serialized = JsonSerializer.Serialize(parsed, options);
        Assert.Contains("\"status\":\"PENDING_REVIEW\"", serialized);
        Assert.Contains("\"createdAt\":\"2027-01-12T07:00:00Z\"", serialized);

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<SamplePayload>("""{"title":"A","password":"p","status":0}""", options));
    }
}
