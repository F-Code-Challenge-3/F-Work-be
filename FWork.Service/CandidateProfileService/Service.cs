using System.Text.Json;
using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FWork.Service.CandidateProfileService;

public sealed class Service(
    AppDbContext db,
    IValidator<Request.UpdateProfileRequest> validator) : ICandidateProfileService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public async Task<Response.ProfileResponse> GetAsync(Guid accountId, CancellationToken ct)
    {
        var account = await db.Accounts
            .AsNoTracking()
            .Include(a => a.CandidateProfile)
            .FirstOrDefaultAsync(a => a.AccountId == accountId, ct)
            ?? throw new NotFoundException("Account not found.", "ACCOUNT_NOT_FOUND");

        var profile = account.CandidateProfile;
        return new Response.ProfileResponse
        {
            FullName = account.FullName,
            Email = account.Email,
            Phone = profile?.Phone,
            About = profile?.About,
            Skills = profile?.Skills ?? [],
            Educations = DeserializeList<Response.EducationDto>(profile?.Educations),
            Experiences = DeserializeList<Response.ExperienceDto>(profile?.Experiences),
            Projects = DeserializeList<Response.ProjectDto>(profile?.Projects)
        };
    }

    public async Task<Response.ProfileResponse> UpdateAsync(
        Guid accountId,
        Request.UpdateProfileRequest request,
        CancellationToken ct)
    {
        await ValidationHelper.ValidateOrThrowAsync(validator, request, ct);

        var account = await db.Accounts
            .Include(a => a.CandidateProfile)
            .FirstOrDefaultAsync(a => a.AccountId == accountId, ct)
            ?? throw new NotFoundException("Account not found.", "ACCOUNT_NOT_FOUND");

        account.FullName = request.FullName.Trim();

        var educations = request.Educations
            .Select(e => new Response.EducationDto
            {
                School = e.School.Trim(),
                Major = string.IsNullOrWhiteSpace(e.Major) ? null : e.Major.Trim(),
                StartDate = e.StartDate!.Value,
                EndDate = e.EndDate
            })
            .ToList();

        var experiences = request.Experiences
            .Select(e => new Response.ExperienceDto
            {
                Company = e.Company.Trim(),
                Position = e.Position.Trim(),
                StartDate = e.StartDate!.Value,
                EndDate = e.EndDate,
                Description = string.IsNullOrWhiteSpace(e.Description) ? null : e.Description.Trim()
            })
            .ToList();

        var projects = request.Projects
            .Select(p => new Response.ProjectDto
            {
                Name = p.Name.Trim(),
                Description = string.IsNullOrWhiteSpace(p.Description) ? null : p.Description.Trim(),
                Link = string.IsNullOrWhiteSpace(p.Link) ? null : p.Link.Trim()
            })
            .ToList();

        var skills = request.Skills.Select(s => s.Trim()).ToArray();
        var phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        var about = string.IsNullOrWhiteSpace(request.About) ? null : request.About.Trim();

        if (account.CandidateProfile is null)
        {
            account.CandidateProfile = new CandidateProfile
            {
                AccountId = accountId,
                Phone = phone,
                About = about,
                Skills = skills,
                Educations = JsonSerializer.Serialize(educations, JsonOptions),
                Experiences = JsonSerializer.Serialize(experiences, JsonOptions),
                Projects = JsonSerializer.Serialize(projects, JsonOptions)
            };
            db.CandidateProfiles.Add(account.CandidateProfile);
        }
        else
        {
            account.CandidateProfile.Phone = phone;
            account.CandidateProfile.About = about;
            account.CandidateProfile.Skills = skills;
            account.CandidateProfile.Educations = JsonSerializer.Serialize(educations, JsonOptions);
            account.CandidateProfile.Experiences = JsonSerializer.Serialize(experiences, JsonOptions);
            account.CandidateProfile.Projects = JsonSerializer.Serialize(projects, JsonOptions);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Yêu cầu khác vừa tạo hồ sơ này trước. PUT thay toàn bộ nên chỉ cần ghi đè lên bản đó.
            db.ChangeTracker.Clear();
            return await UpdateAsync(accountId, request, ct);
        }

        return new Response.ProfileResponse
        {
            FullName = account.FullName,
            Email = account.Email,
            Phone = phone,
            About = about,
            Skills = skills,
            Educations = educations,
            Experiences = experiences,
            Projects = projects
        };
    }

    private static IReadOnlyList<T> DeserializeList<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
    }
}
