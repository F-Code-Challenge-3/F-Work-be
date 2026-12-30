using FWork.Repository.Enum;
using FWork.Service.Common;

namespace FWork.Service.JobService;

public interface IJobService
{
    // Public (UC-09)
    Task<PagedResult<Response.PublicJobSummary>> SearchPublicAsync(Request.PublicJobQuery query, CancellationToken ct);
    Task<Response.PublicJobDetail> GetPublicDetailAsync(Guid jobId, CancellationToken ct);

    // Recruiter (UC-07, UC-08)
    Task<Response.ManagedJobDetail> CreateDraftAsync(Guid recruiterAccountId, Request.UpsertJobRequest request, CancellationToken ct);
    Task<Response.ManagedJobDetail> UpdateAsync(Guid recruiterAccountId, Guid jobId, Request.UpsertJobRequest request, CancellationToken ct);
    Task<Response.ManagedJobDetail> SubmitAsync(Guid recruiterAccountId, Guid jobId, CancellationToken ct);
    Task<PagedResult<Response.RecruiterJobSummary>> GetRecruiterJobsAsync(Guid recruiterAccountId, JobStatus? status, int page, CancellationToken ct);
    Task<Response.ManagedJobDetail> GetRecruiterJobDetailAsync(Guid recruiterAccountId, Guid jobId, CancellationToken ct);
    Task<Response.ManagedJobDetail> CloseAsync(Guid recruiterAccountId, Guid jobId, CancellationToken ct);
    Task<Response.ManagedJobDetail> CopyAsync(Guid recruiterAccountId, Guid jobId, CancellationToken ct);

    // Admin (UC-27; restore deferred to P2)
    Task<PagedResult<Response.AdminJobSummary>> GetAdminJobsAsync(JobStatus? status, int page, CancellationToken ct);
    Task<Response.ManagedJobDetail> GetAdminJobDetailAsync(Guid jobId, CancellationToken ct);
    Task ApproveAsync(Guid adminAccountId, Guid jobId, CancellationToken ct);
    Task RejectAsync(Guid adminAccountId, Guid jobId, Request.RejectJobRequest request, CancellationToken ct);
}
