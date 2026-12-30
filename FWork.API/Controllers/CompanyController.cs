using FWork.API.Constants;
using FWork.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Companies = FWork.Service.CompanyService;

namespace FWork.API.Controllers;

[Route("api/v1")]
public sealed class CompanyController(Companies.ICompanyService service) : ApiControllerBase
{
    [HttpPost("candidate/company")]
    [Authorize(Policy = AuthConstants.CandidatePolicy)]
    public async Task<ActionResult<ApiResponse<Companies.Response.CompanyDetail>>> Register(Companies.Request.CompanyRequest request, CancellationToken ct)
        => SuccessCreated(await service.RegisterAsync(AccountId, request, ct));

    [HttpGet("recruiter/company")]
    [Authorize(Policy = AuthConstants.RecruiterPolicy)]
    public async Task<ActionResult<ApiResponse<Companies.Response.CompanyDetail>>> Get(CancellationToken ct)
        => Success(await service.GetAsync(AccountId, ct));

    [HttpPut("recruiter/company")]
    [Authorize(Policy = AuthConstants.RecruiterPolicy)]
    public async Task<ActionResult<ApiResponse<Companies.Response.CompanyDetail>>> Resubmit(Companies.Request.CompanyRequest request, CancellationToken ct)
        => Success(await service.ResubmitAsync(AccountId, request, ct));
}
