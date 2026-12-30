namespace FWork.Service.CompanyService;

public interface ICompanyService
{
    Task<Response.CompanyDetail> GetAsync(Guid ownerId, CancellationToken ct);
    Task<Response.CompanyDetail> RegisterAsync(Guid ownerId, Request.CompanyRequest request, CancellationToken ct);
    Task<Response.CompanyDetail> ResubmitAsync(Guid ownerId, Request.CompanyRequest request, CancellationToken ct);
}
