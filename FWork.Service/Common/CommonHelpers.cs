using FluentValidation;
using FluentValidation.Results;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.Common;

public sealed class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalItems { get; init; }
    public int TotalPages { get; init; }
}

public static class PaginationExtensions
{
    public static int NormalizePage(int page) => page < 1 ? 1 : page;

    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var normalizedPage = NormalizePage(page);
        var safePageSize = pageSize < 1 ? 10 : pageSize;

        var totalItems = await query.CountAsync(ct);
        var totalPages = totalItems == 0 ? 0 : (int)Math.Ceiling(totalItems / (double)safePageSize);

        var items = totalItems == 0 || normalizedPage > totalPages
            ? []
            : await query
                .Skip((normalizedPage - 1) * safePageSize)
                .Take(safePageSize)
                .ToListAsync(ct);

        return new PagedResult<T>
        {
            Items = items,
            Page = normalizedPage,
            PageSize = safePageSize,
            TotalItems = totalItems,
            TotalPages = totalPages
        };
    }
}

public static class ValidationHelper
{
    public static async Task ValidateOrThrowAsync<T>(
        IValidator<T> validator,
        T instance,
        CancellationToken ct)
    {
        var result = await validator.ValidateAsync(instance, ct);
        if (!result.IsValid)
        {
            ThrowFromResult(result);
        }
    }

    public static void ThrowFromResult(ValidationResult result)
    {
        var errors = result.Errors
            .Select(e => new FieldError(ToCamelCaseFieldPath(e.PropertyName), e.ErrorMessage))
            .ToList();

        throw new FieldValidationException(errors);
    }

    public static string ToCamelCaseFieldPath(string propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
        {
            return string.Empty;
        }

        var segments = propertyName.Split('.', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            var bracketIndex = segment.IndexOf('[');
            if (bracketIndex >= 0)
            {
                var name = segment[..bracketIndex];
                var suffix = segment[bracketIndex..];
                segments[i] = ToCamelCase(name) + suffix;
            }
            else
            {
                segments[i] = ToCamelCase(segment);
            }
        }

        return string.Join('.', segments);
    }

    private static string ToCamelCase(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        if (value.Length == 1)
        {
            return char.ToLowerInvariant(value[0]).ToString();
        }

        return char.ToLowerInvariant(value[0]) + value[1..];
    }

    public static bool IsValidHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}

public static class SecurityHelpers
{
    public static string Sha256Hex(string raw)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexStringLower(bytes);
    }
}
