using FWork.API.Constants;
using FWork.API.Models;
using FWork.Repository.Enum;
using FWork.Service.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Verifications = FWork.Service.VerificationService;

namespace FWork.API.Controllers;

[Route("api/v1/admin/identity-verifications")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
public sealed class AdminIdentityVerificationsController(Verifications.IVerificationService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<Verifications.Response.AdminIdentitySummary>>>> GetList(
        [FromQuery] VerificationStatus status = VerificationStatus.PENDING,
        [FromQuery] int page = 1,
        CancellationToken ct = default)
        => Success(await service.GetAdminIdentitiesAsync(status, page, ct));

    [HttpGet("{identityVerificationId:guid}")]
    public async Task<ActionResult<ApiResponse<Verifications.Response.AdminIdentityDetail>>> GetDetail(
        Guid identityVerificationId, CancellationToken ct)
        => Success(await service.GetAdminIdentityDetailAsync(AccountId, identityVerificationId, ct));

    [HttpPost("{identityVerificationId:guid}/approve")]
    public async Task<ActionResult<ApiResponse<object?>>> Approve(Guid identityVerificationId, CancellationToken ct)
    {
        await service.ApproveIdentityAsync(AccountId, identityVerificationId, ct);
        return Success();
    }

    [HttpPost("{identityVerificationId:guid}/reject")]
    public async Task<ActionResult<ApiResponse<object?>>> Reject(
        Guid identityVerificationId, Verifications.Request.RejectVerificationRequest request, CancellationToken ct)
    {
        await service.RejectIdentityAsync(AccountId, identityVerificationId, request, ct);
        return Success();
    }
}
