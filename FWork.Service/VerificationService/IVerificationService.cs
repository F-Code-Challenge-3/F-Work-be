using FWork.Repository.Enum;
using FWork.Service.Common;

namespace FWork.Service.VerificationService;

public interface IVerificationService
{
    // Candidate (UC-04)
    Task<Response.CandidateIdentityDetail> GetIdentityAsync(Guid accountId, CancellationToken ct);
    Task<Response.CandidateIdentityDetail> SubmitIdentityAsync(Guid accountId, Request.SubmitIdentityRequest request, CancellationToken ct);

    // Admin (UC-26)
    Task<PagedResult<Response.AdminIdentitySummary>> GetAdminIdentitiesAsync(VerificationStatus status, int page, CancellationToken ct);
    /// <summary>Mỗi lần gọi ghi một dòng nhật ký truy cập (BR-046).</summary>
    Task<Response.AdminIdentityDetail> GetAdminIdentityDetailAsync(Guid adminAccountId, Guid identityVerificationId, CancellationToken ct);
    Task ApproveIdentityAsync(Guid adminAccountId, Guid identityVerificationId, CancellationToken ct);
    Task RejectIdentityAsync(Guid adminAccountId, Guid identityVerificationId, Request.RejectVerificationRequest request, CancellationToken ct);
    Task<PagedResult<Response.AdminCompanySummary>> GetAdminCompaniesAsync(VerificationStatus status, int page, CancellationToken ct);
    Task<Response.AdminCompanyDetail> GetAdminCompanyDetailAsync(Guid companyId, CancellationToken ct);
    Task ApproveCompanyAsync(Guid adminAccountId, Guid companyId, CancellationToken ct);
    Task RejectCompanyAsync(Guid adminAccountId, Guid companyId, Request.RejectVerificationRequest request, CancellationToken ct);
}
