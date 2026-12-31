using FWork.Repository.Enum;

namespace FWork.Service.VerificationService;

public static class Response
{
    /// <summary>Status là trạng thái của lần gửi gần nhất, hoặc NOT_SUBMITTED khi chưa gửi lần nào.</summary>
    public sealed record CandidateIdentityDetail(string Status, string? DocumentNumber, string? RejectReason, DateTimeOffset? SubmittedAt);

    /// <summary>Không có số giấy tờ, vì chỉ lần mở chi tiết mới được ghi nhật ký truy cập (BR-046).</summary>
    public sealed record AdminIdentitySummary(Guid IdentityVerificationId, string FullName, string Email,
        VerificationStatus Status, DateTimeOffset SubmittedAt);

    public sealed record AdminIdentityDetail(Guid IdentityVerificationId, string FullName, string Email,
        VerificationStatus Status, DateTimeOffset SubmittedAt, string DocumentNumber, string? RejectReason);

    public sealed record AdminCompanySummary(Guid CompanyId, string Name, string TaxCode,
        VerificationStatus Status, DateTimeOffset SubmittedAt);

    public sealed record AdminCompanyDetail(Guid CompanyId, string Name, string TaxCode, string Address, string? Website,
        string? Description, VerificationStatus Status, string? RejectReason, DateTimeOffset SubmittedAt,
        string OwnerName, string OwnerEmail);
}
