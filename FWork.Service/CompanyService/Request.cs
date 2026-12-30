namespace FWork.Service.CompanyService;

public static class Request
{
    public sealed record CompanyRequest(string Name, string TaxCode, string Address, string? Website, string? Description);
}
