namespace FWork.Service.Exceptions;

public sealed record FieldError(string Field, string Message);

public abstract class AppException(
    string message,
    string errorCode,
    int statusCode,
    IReadOnlyList<FieldError>? errors = null) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
    public int StatusCode { get; } = statusCode;
    public IReadOnlyList<FieldError> Errors { get; } = errors ?? [];
}

public sealed class BadRequestException(
    string message,
    string errorCode = "BAD_REQUEST",
    IReadOnlyList<FieldError>? errors = null)
    : AppException(message, errorCode, 400, errors);

public sealed class FieldValidationException(
    IReadOnlyList<FieldError> errors,
    string message = "Validation failed.",
    string errorCode = "VALIDATION_FAILED")
    : AppException(message, errorCode, 400, errors);

public sealed class UnauthorizedException(
    string message = "Authentication required.",
    string errorCode = "SESSION_EXPIRED")
    : AppException(message, errorCode, 401);

public sealed class ForbiddenException(
    string message = "Access denied.",
    string errorCode = "ROLE_REQUIRED")
    : AppException(message, errorCode, 403);

public sealed class NotFoundException(
    string message,
    string errorCode)
    : AppException(message, errorCode, 404);

public sealed class ConflictException(
    string message,
    string errorCode,
    IReadOnlyList<FieldError>? errors = null)
    : AppException(message, errorCode, 409, errors);

public sealed class UnprocessableEntityException(
    string message,
    string errorCode,
    IReadOnlyList<FieldError>? errors = null)
    : AppException(message, errorCode, 422, errors);

public sealed class TooManyRequestsException(
    string message,
    string errorCode = "TOO_MANY_REQUESTS",
    int? retryAfterSeconds = null)
    : AppException(message, errorCode, 429)
{
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}
