using FWork.API.Constants;
using FWork.API.Models;
using FWork.Repository.Enum;
using FWork.Service.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Verifications = FWork.Service.VerificationService;

namespace FWork.API.Controllers;

[Route("api/v1/admin/companies")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
public sealed class AdminCompaniesController(Verifications.IVerificationService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<Verifications.Response.AdminCompanySummary>>>> GetList(
        [FromQuery] VerificationStatus status = VerificationStatus.PENDING,
        [FromQuery] int page = 1,
        CancellationToken ct = default)
        => Success(await service.GetAdminCompaniesAsync(status, page, ct));

    [HttpGet("{companyId:guid}")]
    public async Task<ActionResult<ApiResponse<Verifications.Response.AdminCompanyDetail>>> GetDetail(
        Guid companyId, CancellationToken ct)
        => Success(await service.GetAdminCompanyDetailAsync(companyId, ct));

    [HttpPost("{companyId:guid}/approve")]
    public async Task<ActionResult<ApiResponse<object?>>> Approve(Guid companyId, CancellationToken ct)
    {
        await service.ApproveCompanyAsync(AccountId, companyId, ct);
        return Success();
    }

    [HttpPost("{companyId:guid}/reject")]
    public async Task<ActionResult<ApiResponse<object?>>> Reject(
        Guid companyId, Verifications.Request.RejectVerificationRequest request, CancellationToken ct)
    {
        await service.RejectCompanyAsync(AccountId, companyId, request, ct);
        return Success();
    }
}
