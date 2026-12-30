using System.Text.Json;
using FluentValidation;
using FWork.API.Filters;
using FWork.API.Models;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.WebUtilities;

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
            new UtcDateTimeOffsetJsonConverter()
        }
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (AppException ex) when (!context.Response.HasStarted)
        {
            logger.LogWarning("Handled application error {ErrorCode} ({StatusCode}): {Message}",
                ex.ErrorCode, ex.StatusCode, ex.Message);

            int? retryAfter = ex is TooManyRequestsException { RetryAfterSeconds: > 0 } tmr
                ? tmr.RetryAfterSeconds
                : null;
            await WriteErrorAsync(context, ex.StatusCode, ex.ErrorCode, ex.Message, ex.Errors, retryAfter);
        }
        catch (ValidationException ex) when (!context.Response.HasStarted)
        {
            var errors = ex.Errors
                .Select(e => new FieldError(ValidationHelper.ToCamelCaseFieldPath(e.PropertyName), e.ErrorMessage))
                .ToList();

            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, "VALIDATION_FAILED", "Validation failed.", errors);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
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

    internal static Task WriteStatusCodeAsync(StatusCodeContext status)
    {
        var context = status.HttpContext;
        int code = context.Response.StatusCode;
        var errorCode = code switch
        {
            400 => "VALIDATION_FAILED",
            401 => "SESSION_EXPIRED",
            403 => "ROLE_REQUIRED",
            404 => "NOT_FOUND",
            405 => "METHOD_NOT_ALLOWED",
            415 => "UNSUPPORTED_MEDIA_TYPE",
            500 => "INTERNAL_ERROR",
            _ => $"HTTP_{code}"
        };
        var payload = ApiResponse<object?>.Fail(code, errorCode, ReasonPhrases.GetReasonPhrase(code), context.TraceIdentifier);
        return context.Response.WriteAsJsonAsync(payload, JsonOptions);
    }

    private static Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        string errorCode,
        string message,
        IReadOnlyList<FieldError> errors,
        int? retryAfterSeconds = null)
    {
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        if (retryAfterSeconds.HasValue)
        {
            context.Response.Headers.RetryAfter = retryAfterSeconds.Value.ToString();
        }

        var payload = ApiResponse<object?>.Fail(statusCode, errorCode, message, context.TraceIdentifier, errors);
        return context.Response.WriteAsJsonAsync(payload, JsonOptions);
    }
}
