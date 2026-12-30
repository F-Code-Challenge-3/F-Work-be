using FWork.Repository.Enum;

namespace FWork.Service.CompanyService;

public static class Response
{
    public sealed record CompanyDetail(Guid CompanyId, string Name, string TaxCode, string Address, string? Website,
        string? Description, VerificationStatus Status, string? RejectReason, DateTimeOffset SubmittedAt);
}
