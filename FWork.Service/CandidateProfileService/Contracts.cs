namespace FWork.Service.CandidateProfileService;

public static class Request
{
    public sealed class EducationItem
    {
        public string School { get; set; } = string.Empty;
        public string? Major { get; set; }
        public DateOnly? StartDate { get; set; }
        public DateOnly? EndDate { get; set; }
    }

    public sealed class ExperienceItem
    {
        public string Company { get; set; } = string.Empty;
        public string Position { get; set; } = string.Empty;
        public DateOnly? StartDate { get; set; }
        public DateOnly? EndDate { get; set; }
        public string? Description { get; set; }
    }

    public sealed class ProjectItem
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? Link { get; set; }
    }

    public sealed class UpdateProfileRequest
    {
        public string FullName { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string? About { get; set; }
        public List<string> Skills { get; set; } = [];
        public List<EducationItem> Educations { get; set; } = [];
        public List<ExperienceItem> Experiences { get; set; } = [];
        public List<ProjectItem> Projects { get; set; } = [];
    }
}

public static class Response
{
    public sealed class EducationDto
    {
        public string School { get; init; } = string.Empty;
        public string? Major { get; init; }
        public DateOnly StartDate { get; init; }
        public DateOnly? EndDate { get; init; }
    }

    public sealed class ExperienceDto
    {
        public string Company { get; init; } = string.Empty;
        public string Position { get; init; } = string.Empty;
        public DateOnly StartDate { get; init; }
        public DateOnly? EndDate { get; init; }
        public string? Description { get; init; }
    }

    public sealed class ProjectDto
    {
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }
        public string? Link { get; init; }
    }

    public sealed class ProfileResponse
    {
        public string FullName { get; init; } = string.Empty;
        public string Email { get; init; } = string.Empty;
        public string? Phone { get; init; }
        public string? About { get; init; }
        public IReadOnlyList<string> Skills { get; init; } = [];
        public IReadOnlyList<EducationDto> Educations { get; init; } = [];
        public IReadOnlyList<ExperienceDto> Experiences { get; init; } = [];
        public IReadOnlyList<ProjectDto> Projects { get; init; } = [];
    }
}
