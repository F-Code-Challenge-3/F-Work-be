using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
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
    IValidator<Request.RenameCvRequest> renameValidator,
    ILogger<Service> logger) : ICvService
{
    private const int MaxActiveCvs = 5;

    public async Task<IReadOnlyList<Response.CvItem>> GetListAsync(Guid accountId, CancellationToken ct)
        => await db.Cvs
            .AsNoTracking()
            .Where(c => c.AccountId == accountId && c.DeletedAt == null)
            .OrderByDescending(c => c.UploadedAt)
            .ThenByDescending(c => c.CvId)
            .Select(c => new Response.CvItem
            {
                CvId = c.CvId,
                Name = c.Name,
                FileSize = c.FileSize,
                HasText = c.TextContent != null,
                UploadedAt = c.UploadedAt
            })
            .ToListAsync(ct);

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

    public async Task<Response.CvItem> RenameAsync(
        Guid accountId,
        Guid cvId,
        Request.RenameCvRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(renameValidator, request, ct);

        var cv = await db.Cvs
            .FirstOrDefaultAsync(c => c.CvId == cvId && c.AccountId == accountId && c.DeletedAt == null, ct)
            ?? throw CvNotFound();

        cv.Name = request.Name.Trim();
        await db.SaveChangesAsync(ct);

        return new Response.CvItem
        {
            CvId = cv.CvId,
            Name = cv.Name,
            FileSize = cv.FileSize,
            HasText = cv.TextContent is not null,
            UploadedAt = cv.UploadedAt
        };
    }

    public async Task DeleteAsync(Guid accountId, Guid cvId, CancellationToken ct)
    {
        string? storageKeyToDelete = null;

        await using (var tx = await db.BeginTransactionIfRelationalAsync(ct))
        {
            var rows = db.Cvs.Where(c => c.CvId == cvId && c.AccountId == accountId && c.DeletedAt == null);
            await db.LockRowsAsync(rows, c => c.CvId, ct);

            var cv = await rows.SingleOrDefaultAsync(ct) ?? throw CvNotFound();

            var isUsedByApplication = await db.Applications.AnyAsync(a => a.CvId == cvId, ct);
            if (isUsedByApplication)
            {
                // Preserve the CV record and file so existing applications can still open the submitted PDF (BR-020, BR-047).
                cv.DeletedAt = DateTimeOffset.UtcNow;
            }
            else
            {
                storageKeyToDelete = cv.StorageKey;
                db.Cvs.Remove(cv);
            }

            await db.SaveAndCommitAsync(tx, ct);
        }

        // Delete the physical file only after DB commit succeeds so a failed commit never breaks the DB row.
        if (storageKeyToDelete is not null)
        {
            await TryDeleteFileAsync(storageKeyToDelete, "after deleting CV record");
        }
    }

    public async Task<Response.CvFileResult> OpenFileAsync(Guid accountId, Guid cvId, CancellationToken ct)
    {
        var cv = await db.Cvs
            .AsNoTracking()
            .Where(c => c.CvId == cvId && c.AccountId == accountId && c.DeletedAt == null)
            .Select(c => new { c.Name, c.StorageKey })
            .FirstOrDefaultAsync(ct)
            ?? throw CvNotFound();

        var stream = await fileStorage.OpenReadAsync(cv.StorageKey, ct) ?? throw CvNotFound();

        try
        {
            db.AccessLogs.Add(new AccessLog
            {
                AccessLogId = Guid.NewGuid(),
                AccountId = accountId,
                ResourceType = AccessLogResourceType.CV,
                ResourceId = cvId,
                AccessedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }

        return new Response.CvFileResult(stream, BuildDownloadFileName(cv.Name));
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

    private Task TryDeleteOrphanAsync(string storageKey)
        => TryDeleteFileAsync(storageKey, "after database failure");

    private async Task TryDeleteFileAsync(string storageKey, string context)
    {
        try
        {
            await fileStorage.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to delete CV file {StorageKey} {Context}.", storageKey, context);
        }
    }

    private static string BuildDownloadFileName(string name)
    {
        var sanitized = new string(name
            .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || char.IsControl(ch) ? '_' : ch)
            .ToArray())
            .Trim();

        if (string.IsNullOrWhiteSpace(sanitized))
        {
            return "cv.pdf";
        }

        return sanitized.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            ? sanitized
            : $"{sanitized}.pdf";
    }

    private static NotFoundException CvNotFound()
        => new("CV not found.", "CV_NOT_FOUND");

    private static UnprocessableEntityException CvLimitReached()
        => new("Bạn đã lưu tối đa 5 CV. Vui lòng xóa bớt trước khi tải lên.", "CV_LIMIT_REACHED");
}
