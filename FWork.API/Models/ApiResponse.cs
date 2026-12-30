using FWork.Service.Exceptions;

namespace FWork.API.Models;

public sealed class ApiResponse<T>
{
    public bool IsSuccess { get; init; }
    public int Code { get; init; }
    public string? ErrorCode { get; init; }
    public string Message { get; init; } = string.Empty;
    public T? Value { get; init; }
    public IReadOnlyList<FieldError> Errors { get; init; } = [];
    public string TraceId { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; }

    public static ApiResponse<T> Ok(T? value, int code, string traceId, string message = "Success") => new()
    {
        IsSuccess = true,
        Code = code,
        ErrorCode = null,
        Message = message,
        Value = value,
        Errors = [],
        TraceId = traceId,
        Timestamp = DateTimeOffset.UtcNow
    };

    public static ApiResponse<T> Fail(
        int code,
        string errorCode,
        string message,
        string traceId,
        IReadOnlyList<FieldError>? errors = null) => new()
    {
        IsSuccess = false,
        Code = code,
        ErrorCode = errorCode,
        Message = message,
        Value = default,
        Errors = errors ?? [],
        TraceId = traceId,
        Timestamp = DateTimeOffset.UtcNow
    };
}
