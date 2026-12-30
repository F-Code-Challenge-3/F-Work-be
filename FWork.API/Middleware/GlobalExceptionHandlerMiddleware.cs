using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using FWork.API.Filters;
using FWork.API.Models;
using FWork.Service.Common;
using FWork.Service.Exceptions;

namespace FWork.API.Middleware;

public sealed class GlobalExceptionHandlerMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionHandlerMiddleware> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper),
            new UtcDateTimeOffsetJsonConverter()
        }
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (AppException ex)
        {
            logger.LogWarning("Handled application error {ErrorCode} ({StatusCode}): {Message}",
                ex.ErrorCode, ex.StatusCode, ex.Message);

            int? retryAfter = ex is TooManyRequestsException { RetryAfterSeconds: > 0 } tmr
                ? tmr.RetryAfterSeconds
                : null;
            await WriteErrorAsync(context, ex.StatusCode, ex.ErrorCode, ex.Message, ex.Errors, retryAfter);
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors
                .Select(e => new FieldError(ValidationHelper.ToCamelCaseFieldPath(e.PropertyName), e.ErrorMessage))
                .ToList();

            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, "VALIDATION_FAILED", "Validation failed.", errors);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception while processing {Method} {Path} (TraceId: {TraceId})",
                context.Request.Method, context.Request.Path, context.TraceIdentifier);

            await WriteErrorAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "INTERNAL_ERROR",
                "An unexpected error occurred.",
                []);
        }
    }

    private static async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        string errorCode,
        string message,
        IReadOnlyList<FieldError> errors,
        int? retryAfterSeconds = null)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        if (retryAfterSeconds.HasValue)
        {
            context.Response.Headers.RetryAfter = retryAfterSeconds.Value.ToString();
        }

        var payload = ApiResponse<object?>.Fail(statusCode, errorCode, message, context.TraceIdentifier, errors);
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
