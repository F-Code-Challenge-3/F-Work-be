using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.CvService.Validator;
using FWork.Service.Exceptions;
using FWork.Service.FileStorageService;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FWork.Service.CvService;

public sealed class Service(
    AppDbContext db,
    IFileStorageService fileStorage,
    IValidator<Request.UploadCvRequest> uploadValidator,
    ILogger<Service> logger) : ICvService
{
    private const int MaxActiveCvs = 5;

    public async Task<Response.CvItem> UploadAsync(
        Guid accountId,
        Request.UploadCvRequest request,
        Stream fileContent,
        CancellationToken ct)
    {
        var pdfBytes = await ReadBoundedAsync(fileContent, UploadCvRequestValidator.MaxFileSizeBytes, ct);
        request.FileSize = pdfBytes.Length > UploadCvRequestValidator.MaxFileSizeBytes
            ? pdfBytes.Length
            : (request.FileSize > 0 ? request.FileSize : pdfBytes.Length);

        var validationResult = await uploadValidator.ValidateAsync(request, ct);
        var errors = validationResult.Errors
            .Select(e =>
            {
                var field = ValidationHelper.ToCamelCaseFieldPath(e.PropertyName);
                return new FieldError(field == "fileSize" ? "file" : field, e.ErrorMessage);
            })
            .ToList();

        string? textContent = null;
        var fileAlreadyFailed = errors.Any(e => e.Field == "file");
        if (!fileAlreadyFailed)
        {
            if (pdfBytes.Length != request.FileSize)
            {
                errors.Add(new FieldError("file", "Kích thước file CV không hợp lệ."));
            }
            else
            {
                try
                {
                    textContent = await PdfTextExtractor.ExtractTextOrThrowAsync(pdfBytes, logger, ct);
                }
                catch (InvalidDataException ex)
                {
                    errors.Add(new FieldError("file", ex.Message));
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new FieldValidationException(errors);
        }

        var existingCount = await db.Cvs
            .AsNoTracking()
            .CountAsync(c => c.AccountId == accountId && c.DeletedAt == null, ct);
        if (existingCount >= MaxActiveCvs)
        {
            throw CvLimitReached();
        }

        await using var uploadStream = new MemoryStream(pdfBytes, writable: false);
        var storageKey = await fileStorage.SaveAsync(uploadStream, ct);

        try
        {
            await using var tx = await db.BeginTransactionIfRelationalAsync(ct);

            // Serialize concurrent uploads per account so two requests cannot bypass the 5-CV limit.
            await db.LockRowsAsync(
                db.Accounts.Where(a => a.AccountId == accountId),
                a => a.AccountId,
                ct);

            var lockedCount = await db.Cvs.CountAsync(c => c.AccountId == accountId && c.DeletedAt == null, ct);
            if (lockedCount >= MaxActiveCvs)
            {
                throw CvLimitReached();
            }

            var cv = new Cv
            {
                CvId = Guid.NewGuid(),
                AccountId = accountId,
                Name = request.Name.Trim(),
                StorageKey = storageKey,
                FileSize = pdfBytes.Length,
                TextContent = textContent,
                UploadedAt = DateTimeOffset.UtcNow,
                DeletedAt = null
            };

            db.Cvs.Add(cv);
            await db.SaveAndCommitAsync(tx, ct);

            return new Response.CvItem
            {
                CvId = cv.CvId,
                Name = cv.Name,
                FileSize = cv.FileSize,
                HasText = cv.TextContent is not null,
                UploadedAt = cv.UploadedAt
            };
        }
        catch
        {
            // When the CV row is written and only the commit reports an error, the database may still have kept the row.
            // A leftover file is better than a lost CV.
            if (db.ChangeTracker.Entries<Cv>().All(e => e.State != EntityState.Unchanged))
            {
                await TryDeleteOrphanAsync(storageKey);
            }

            throw;
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        var limit = maxBytes + 1;

        while (buffer.Length < limit)
        {
            var remaining = limit - (int)buffer.Length;
            var read = await stream.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, remaining)), ct);
            if (read == 0)
            {
                break;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private async Task TryDeleteOrphanAsync(string storageKey)
    {
        try
        {
            await fileStorage.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to delete orphaned CV file {StorageKey} after database failure.", storageKey);
        }
    }

    private static UnprocessableEntityException CvLimitReached()
        => new("Bạn đã lưu tối đa 5 CV. Vui lòng xóa bớt trước khi tải lên.", "CV_LIMIT_REACHED");
}
