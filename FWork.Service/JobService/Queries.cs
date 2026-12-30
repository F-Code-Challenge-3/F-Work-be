using FWork.Repository.Enum;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.JobService;

public sealed partial class Service
{
    public async Task<PagedResult<Response.PublicJobSummary>> SearchPublicAsync(
        Request.PublicJobQuery query,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var jobs = db.Jobs
            .AsNoTracking()
            .Where(j => j.Status == JobStatus.PUBLISHED && j.Deadline != null && j.Deadline > now);

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.Trim().ToLowerInvariant();
            jobs = jobs.Where(j =>
                j.Title.ToLower().Contains(keyword)
                || j.Company.Name.ToLower().Contains(keyword));
        }

        if (!string.IsNullOrWhiteSpace(query.Location))
        {
            var location = query.Location.Trim().ToLowerInvariant();
            jobs = jobs.Where(j => j.Location != null && j.Location.ToLower().Contains(location));
        }

        if (query.EmploymentType.HasValue)
        {
            if (!Enum.IsDefined(query.EmploymentType.Value))
            {
                throw new FieldValidationException([new FieldError("employmentType", "Loại hình công việc không hợp lệ.")]);
            }

            jobs = jobs.Where(j => j.EmploymentType == query.EmploymentType.Value);
        }

        if (query.WorkMode.HasValue)
        {
            if (!Enum.IsDefined(query.WorkMode.Value))
            {
                throw new FieldValidationException([new FieldError("workMode", "Hình thức làm việc không hợp lệ.")]);
            }

            jobs = jobs.Where(j => j.WorkMode == query.WorkMode.Value);
        }

        if (query.MinSalary.HasValue)
        {
            var minSalary = query.MinSalary.Value;
            jobs = jobs.Where(j => j.IsSalaryNegotiable || (j.SalaryMax != null && j.SalaryMax >= minSalary));
        }

        if (!string.IsNullOrWhiteSpace(query.Skill))
        {
            var skill = query.Skill.Trim().ToLowerInvariant();
            if (db.Database.IsNpgsql())
            {
                var escaped = skill
                    .Replace("\\", "\\\\")
                    .Replace("%", "\\%")
                    .Replace("_", "\\_");
                var pattern = $"%{escaped}%";
                jobs = jobs.Where(j => j.Skills.Any(s => EF.Functions.ILike(s, pattern, "\\")));
            }
            else
            {
                jobs = jobs.Where(j => j.Skills.Any(s => s.ToLower().Contains(skill)));
            }
        }

        return await jobs
            .OrderByDescending(j => j.ReviewedAt)
            .ThenByDescending(j => j.CreatedAt)
            .ThenByDescending(j => j.JobId)
            .Select(j => new Response.PublicJobSummary
            {
                JobId = j.JobId,
                Title = j.Title,
                CompanyName = j.Company.Name,
                Skills = j.Skills,
                EmploymentType = j.EmploymentType,
                WorkMode = j.WorkMode,
                Location = j.Location,
                SalaryMin = j.IsSalaryNegotiable ? null : j.SalaryMin,
                SalaryMax = j.IsSalaryNegotiable ? null : j.SalaryMax,
                Deadline = j.Deadline
            })
            .ToPagedResultAsync(query.Page, PublicPageSize, ct);
    }

    public async Task<Response.PublicJobDetail> GetPublicDetailAsync(Guid jobId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var detail = await db.Jobs
            .AsNoTracking()
            .Where(j => j.JobId == jobId && j.Status == JobStatus.PUBLISHED && j.Deadline != null && j.Deadline > now)
            .Select(j => new Response.PublicJobDetail
            {
                JobId = j.JobId,
                Title = j.Title,
                Description = j.Description,
                Skills = j.Skills,
                Requirements = j.Requirements
                    .OrderBy(r => r.SortOrder)
                    .Select(r => new Response.JobRequirementDto
                    {
                        JobRequirementId = r.JobRequirementId,
                        Content = r.Content,
                        IsRequired = r.IsRequired
                    })
                    .ToList(),
                WorkSchedule = j.WorkSchedule,
                EmploymentType = j.EmploymentType,
                WorkMode = j.WorkMode,
                Location = j.Location,
                IsSalaryNegotiable = j.IsSalaryNegotiable,
                SalaryMin = j.IsSalaryNegotiable ? null : j.SalaryMin,
                SalaryMax = j.IsSalaryNegotiable ? null : j.SalaryMax,
                Deadline = j.Deadline,
                Company = new Response.CompanyInfoDto
                {
                    Name = j.Company.Name,
                    Address = j.Company.Address,
                    Website = j.Company.Website,
                    Description = j.Company.Description
                }
            })
            .FirstOrDefaultAsync(ct);

        return detail ?? throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
    }

    public async Task<PagedResult<Response.RecruiterJobSummary>> GetRecruiterJobsAsync(
        Guid recruiterAccountId,
        JobStatus? status,
        int page,
        CancellationToken ct)
    {
        var query = db.Jobs
            .AsNoTracking()
            .Where(j => j.Company.OwnerAccountId == recruiterAccountId);

        if (status.HasValue)
        {
            if (!Enum.IsDefined(status.Value))
            {
                throw new FieldValidationException([new FieldError("status", "Trạng thái tin không hợp lệ.")]);
            }

            query = query.Where(j => j.Status == status.Value);
        }

        return await query
            .OrderByDescending(j => j.CreatedAt)
            .ThenByDescending(j => j.JobId)
            .Select(j => new Response.RecruiterJobSummary
            {
                JobId = j.JobId,
                Title = j.Title,
                Status = j.Status,
                Deadline = j.Deadline,
                ApplicationCount = j.Applications.Count
            })
            .ToPagedResultAsync(page, RecruiterPageSize, ct);
    }

    public async Task<Response.ManagedJobDetail> GetRecruiterJobDetailAsync(
        Guid recruiterAccountId,
        Guid jobId,
        CancellationToken ct)
    {
        var detail = await db.Jobs
            .AsNoTracking()
            .Where(j => j.JobId == jobId && j.Company.OwnerAccountId == recruiterAccountId)
            .Select(j => new Response.ManagedJobDetail
            {
                JobId = j.JobId,
                Title = j.Title,
                Description = j.Description,
                Skills = j.Skills,
                Requirements = j.Requirements
                    .OrderBy(r => r.SortOrder)
                    .Select(r => new Response.JobRequirementDto
                    {
                        JobRequirementId = r.JobRequirementId,
                        Content = r.Content,
                        IsRequired = r.IsRequired
                    })
                    .ToList(),
                WorkSchedule = j.WorkSchedule,
                EmploymentType = j.EmploymentType,
                WorkMode = j.WorkMode,
                Location = j.Location,
                IsSalaryNegotiable = j.IsSalaryNegotiable,
                SalaryMin = j.IsSalaryNegotiable ? null : j.SalaryMin,
                SalaryMax = j.IsSalaryNegotiable ? null : j.SalaryMax,
                Deadline = j.Deadline,
                Company = new Response.CompanyInfoDto
                {
                    Name = j.Company.Name,
                    Address = j.Company.Address,
                    Website = j.Company.Website,
                    Description = j.Company.Description
                },
                Status = j.Status,
                RejectReason = j.Status == JobStatus.REJECTED ? j.RejectReason : null,
                SubmittedAt = j.SubmittedAt
            })
            .FirstOrDefaultAsync(ct);

        return detail ?? throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
    }

    public async Task<PagedResult<Response.AdminJobSummary>> GetAdminJobsAsync(
        JobStatus? status,
        int page,
        CancellationToken ct)
    {
        var effectiveStatus = status ?? JobStatus.PENDING_REVIEW;
        if (!Enum.IsDefined(effectiveStatus))
        {
            throw new FieldValidationException([new FieldError("status", "Trạng thái tin không hợp lệ.")]);
        }

        if (effectiveStatus == JobStatus.DRAFT)
        {
            return new PagedResult<Response.AdminJobSummary>
            {
                Items = [],
                Page = PaginationExtensions.NormalizePage(page),
                PageSize = AdminPageSize,
                TotalItems = 0,
                TotalPages = 0
            };
        }

        return await db.Jobs
            .AsNoTracking()
            .Where(j => j.Status == effectiveStatus)
            .OrderBy(j => j.SubmittedAt)
            .ThenBy(j => j.CreatedAt)
            .ThenBy(j => j.JobId)
            .Select(j => new Response.AdminJobSummary
            {
                JobId = j.JobId,
                Title = j.Title,
                CompanyName = j.Company.Name,
                Status = j.Status,
                Deadline = j.Deadline,
                SubmittedAt = j.SubmittedAt
            })
            .ToPagedResultAsync(page, AdminPageSize, ct);
    }

    public async Task<Response.ManagedJobDetail> GetAdminJobDetailAsync(Guid jobId, CancellationToken ct)
    {
        var detail = await db.Jobs
            .AsNoTracking()
            .Where(j => j.JobId == jobId && j.Status != JobStatus.DRAFT)
            .Select(j => new Response.ManagedJobDetail
            {
                JobId = j.JobId,
                Title = j.Title,
                Description = j.Description,
                Skills = j.Skills,
                Requirements = j.Requirements
                    .OrderBy(r => r.SortOrder)
                    .Select(r => new Response.JobRequirementDto
                    {
                        JobRequirementId = r.JobRequirementId,
                        Content = r.Content,
                        IsRequired = r.IsRequired
                    })
                    .ToList(),
                WorkSchedule = j.WorkSchedule,
                EmploymentType = j.EmploymentType,
                WorkMode = j.WorkMode,
                Location = j.Location,
                IsSalaryNegotiable = j.IsSalaryNegotiable,
                SalaryMin = j.IsSalaryNegotiable ? null : j.SalaryMin,
                SalaryMax = j.IsSalaryNegotiable ? null : j.SalaryMax,
                Deadline = j.Deadline,
                Company = new Response.CompanyInfoDto
                {
                    Name = j.Company.Name,
                    Address = j.Company.Address,
                    Website = j.Company.Website,
                    Description = j.Company.Description
                },
                Status = j.Status,
                RejectReason = j.Status == JobStatus.REJECTED ? j.RejectReason : null,
                SubmittedAt = j.SubmittedAt
            })
            .FirstOrDefaultAsync(ct);

        return detail ?? throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
    }
}
