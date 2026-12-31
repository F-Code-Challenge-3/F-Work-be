using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Notifications = FWork.Service.NotificationService;

namespace FWork.Service.VerificationService;

public sealed class Service(
    AppDbContext db,
    Notifications.INotificationService notificationService,
    IValidator<Request.SubmitIdentityRequest> submitValidator,
    IValidator<Request.RejectVerificationRequest> rejectValidator) : IVerificationService
{
    private const int AdminPageSize = 10;

    public async Task<Response.CandidateIdentityDetail> GetIdentityAsync(Guid accountId, CancellationToken ct)
        => await db.IdentityVerifications.AsNoTracking()
            .Where(v => v.AccountId == accountId)
            .OrderByDescending(v => v.SubmittedAt)
            .Select(v => new Response.CandidateIdentityDetail(v.Status.ToString(), v.DocumentNumber, v.RejectReason, v.SubmittedAt))
            .FirstOrDefaultAsync(ct)
            ?? new Response.CandidateIdentityDetail("NOT_SUBMITTED", null, null, null);

    public async Task<Response.CandidateIdentityDetail> SubmitIdentityAsync(
        Guid accountId, Request.SubmitIdentityRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(submitValidator, request, ct);
        if (await db.IdentityVerifications.AnyAsync(v => v.AccountId == accountId && v.Status != VerificationStatus.REJECTED, ct))
            throw AlreadySubmitted();

        var verification = new IdentityVerification
        {
            IdentityVerificationId = Guid.NewGuid(),
            AccountId = accountId,
            DocumentNumber = request.DocumentNumber,
            Status = VerificationStatus.PENDING,
            SubmittedAt = DateTimeOffset.UtcNow
        };
        db.IdentityVerifications.Add(verification);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { ConstraintName: "ux_identity_verification_active_account" })
        {
            // Hai yêu cầu gửi cùng lúc đều qua được bước kiểm tra ở trên.
            throw AlreadySubmitted();
        }
        return new(verification.Status.ToString(), verification.DocumentNumber, null, verification.SubmittedAt);
    }

    public Task<PagedResult<Response.AdminIdentitySummary>> GetAdminIdentitiesAsync(
        VerificationStatus status, int page, CancellationToken ct)
        => db.IdentityVerifications.AsNoTracking()
            .Where(v => v.Status == status)
            .OrderBy(v => v.SubmittedAt).ThenBy(v => v.IdentityVerificationId)
            .Select(v => new Response.AdminIdentitySummary(
                v.IdentityVerificationId, v.Account.FullName, v.Account.Email, v.Status, v.SubmittedAt))
            .ToPagedResultAsync(page, AdminPageSize, ct);

    public async Task<Response.AdminIdentityDetail> GetAdminIdentityDetailAsync(
        Guid adminAccountId, Guid identityVerificationId, CancellationToken ct)
    {
        var detail = await db.IdentityVerifications.AsNoTracking()
            .Where(v => v.IdentityVerificationId == identityVerificationId)
            .Select(v => new Response.AdminIdentityDetail(v.IdentityVerificationId, v.Account.FullName, v.Account.Email,
                v.Status, v.SubmittedAt, v.DocumentNumber, v.RejectReason))
            .SingleOrDefaultAsync(ct) ?? throw IdentityNotFound();

        db.AccessLogs.Add(new AccessLog
        {
            AccessLogId = Guid.NewGuid(),
            AccountId = adminAccountId,
            ResourceType = AccessLogResourceType.IDENTITY_VERIFICATION,
            ResourceId = identityVerificationId,
            AccessedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return detail;
    }

    public Task ApproveIdentityAsync(Guid adminAccountId, Guid identityVerificationId, CancellationToken ct)
        => ReviewIdentityAsync(adminAccountId, identityVerificationId, rejectReason: null, ct);

    public async Task RejectIdentityAsync(
        Guid adminAccountId, Guid identityVerificationId, Request.RejectVerificationRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(rejectValidator, request, ct);
        await ReviewIdentityAsync(adminAccountId, identityVerificationId, request.Reason, ct);
    }

    public Task<PagedResult<Response.AdminCompanySummary>> GetAdminCompaniesAsync(
        VerificationStatus status, int page, CancellationToken ct)
        => db.Companies.AsNoTracking()
            .Where(c => c.Status == status)
            .OrderBy(c => c.SubmittedAt).ThenBy(c => c.CompanyId)
            .Select(c => new Response.AdminCompanySummary(c.CompanyId, c.Name, c.TaxCode, c.Status, c.SubmittedAt))
            .ToPagedResultAsync(page, AdminPageSize, ct);

    public async Task<Response.AdminCompanyDetail> GetAdminCompanyDetailAsync(Guid companyId, CancellationToken ct)
        => await db.Companies.AsNoTracking()
            .Where(c => c.CompanyId == companyId)
            .Select(c => new Response.AdminCompanyDetail(c.CompanyId, c.Name, c.TaxCode, c.Address, c.Website, c.Description,
                c.Status, c.RejectReason, c.SubmittedAt, c.OwnerAccount.FullName, c.OwnerAccount.Email))
            .SingleOrDefaultAsync(ct) ?? throw CompanyNotFound();

    public Task ApproveCompanyAsync(Guid adminAccountId, Guid companyId, CancellationToken ct)
        => ReviewCompanyAsync(adminAccountId, companyId, rejectReason: null, ct);

    public async Task RejectCompanyAsync(
        Guid adminAccountId, Guid companyId, Request.RejectVerificationRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(rejectValidator, request, ct);
        await ReviewCompanyAsync(adminAccountId, companyId, request.Reason, ct);
    }

    /// <summary>Duyệt khi <paramref name="rejectReason"/> là null, còn lại là từ chối.</summary>
    private async Task ReviewIdentityAsync(Guid adminAccountId, Guid identityVerificationId, string? rejectReason, CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var rows = db.IdentityVerifications.Where(v => v.IdentityVerificationId == identityVerificationId);
        await db.LockRowsAsync(rows, v => v.IdentityVerificationId, ct);
        var verification = await rows.SingleOrDefaultAsync(ct) ?? throw IdentityNotFound();
        if (verification.Status != VerificationStatus.PENDING) throw AlreadyReviewed();

        var now = DateTimeOffset.UtcNow;
        var isApproved = rejectReason is null;
        verification.Status = isApproved ? VerificationStatus.APPROVED : VerificationStatus.REJECTED;
        verification.ReviewedByAccountId = adminAccountId;
        verification.ReviewedAt = now;
        verification.RejectReason = rejectReason;
        var pending = notificationService.Stage(verification.AccountId, RoleType.CANDIDATE,
            isApproved ? NotificationType.IDENTITY_APPROVED : NotificationType.IDENTITY_REJECTED, createdAt: now);
        await db.SaveAndCommitAsync(tx, ct);
        await notificationService.TryPushAsync(pending, ct);
    }

    /// <summary>Duyệt khi <paramref name="rejectReason"/> là null, còn lại là từ chối.</summary>
    private async Task ReviewCompanyAsync(Guid adminAccountId, Guid companyId, string? rejectReason, CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var rows = db.Companies.Where(c => c.CompanyId == companyId);
        await db.LockRowsAsync(rows, c => c.CompanyId, ct);
        var company = await rows.SingleOrDefaultAsync(ct) ?? throw CompanyNotFound();
        if (company.Status != VerificationStatus.PENDING) throw AlreadyReviewed();

        var now = DateTimeOffset.UtcNow;
        var isApproved = rejectReason is null;
        company.Status = isApproved ? VerificationStatus.APPROVED : VerificationStatus.REJECTED;
        company.ReviewedByAccountId = adminAccountId;
        company.ReviewedAt = now;
        company.RejectReason = rejectReason;
        var pending = notificationService.Stage(company.OwnerAccountId, RoleType.RECRUITER,
            isApproved ? NotificationType.COMPANY_APPROVED : NotificationType.COMPANY_REJECTED, createdAt: now);
        await db.SaveAndCommitAsync(tx, ct);
        await notificationService.TryPushAsync(pending, ct);
    }

    private static NotFoundException IdentityNotFound() => new("Identity verification not found.", "IDENTITY_VERIFICATION_NOT_FOUND");
    private static NotFoundException CompanyNotFound() => new("Company not found.", "COMPANY_NOT_FOUND");
    private static ConflictException AlreadyReviewed() => new("Verification is not pending.", "INVALID_STATUS");
    private static ConflictException AlreadySubmitted() => new("Identity verification is pending or approved.", "INVALID_STATUS");
}
