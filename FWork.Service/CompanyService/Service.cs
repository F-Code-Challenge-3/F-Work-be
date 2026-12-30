using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FWork.Service.CompanyService;

public sealed class Service(AppDbContext db, IValidator<Request.CompanyRequest> validator) : ICompanyService
{
    public async Task<Response.CompanyDetail> GetAsync(Guid ownerId, CancellationToken ct)
        => Detail(await db.Companies.AsNoTracking().SingleOrDefaultAsync(c => c.OwnerAccountId == ownerId, ct)
            ?? throw new NotFoundException("Company not found.", "COMPANY_NOT_FOUND"));

    public async Task<Response.CompanyDetail> RegisterAsync(Guid ownerId, Request.CompanyRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(validator, request, ct);
        if (await db.Companies.AnyAsync(c => c.OwnerAccountId == ownerId, ct)) throw AlreadyExists();

        // One SaveChanges transaction creates both the role and the company.
        var company = new Company { CompanyId = Guid.NewGuid(), OwnerAccountId = ownerId };
        db.Companies.Add(company);
        db.AccountRoles.Add(new AccountRole { AccountId = ownerId, Role = RoleType.RECRUITER });
        return await SaveAsync(company, request, ct);
    }

    public async Task<Response.CompanyDetail> ResubmitAsync(Guid ownerId, Request.CompanyRequest request, CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(validator, request, ct);
        await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
        var companies = db.Companies.Where(c => c.OwnerAccountId == ownerId);
        await db.LockRowsAsync(companies, c => c.CompanyId, ct);
        var company = await companies.SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Company not found.", "COMPANY_NOT_FOUND");
        if (company.Status != VerificationStatus.REJECTED)
            throw new ConflictException("Company is not rejected.", "INVALID_STATUS");

        var result = await SaveAsync(company, request, ct);
        if (tx != null) await tx.CommitAsync(ct);
        return result;
    }

    private async Task<Response.CompanyDetail> SaveAsync(Company company, Request.CompanyRequest request, CancellationToken ct)
    {
        company.Name = request.Name.Trim();
        company.TaxCode = request.TaxCode.Trim();
        company.Address = request.Address.Trim();
        company.Website = string.IsNullOrWhiteSpace(request.Website) ? null : request.Website.Trim();
        company.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        company.Status = VerificationStatus.PENDING;
        company.SubmittedAt = DateTimeOffset.UtcNow;
        company.RejectReason = null;
        company.ReviewedAt = null;
        company.ReviewedByAccountId = null;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            if (pg.ConstraintName is "ux_company_owner_account_id" or "PK_AccountRole") throw AlreadyExists();
            if (pg.ConstraintName != "ux_company_tax_code") throw;
            throw new ConflictException("Tax code already used.", "TAX_CODE_ALREADY_USED",
                [new FieldError("taxCode", "Mã số thuế đã được doanh nghiệp khác sử dụng.")]);
        }
        return Detail(company);
    }

    private static ConflictException AlreadyExists() => new("Company already exists.", "COMPANY_ALREADY_EXISTS");

    private static Response.CompanyDetail Detail(Company c) => new(c.CompanyId, c.Name, c.TaxCode, c.Address, c.Website,
        c.Description, c.Status, c.RejectReason, c.SubmittedAt);
}
