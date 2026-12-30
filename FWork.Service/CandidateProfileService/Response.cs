namespace FWork.Service.CandidateProfileService;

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
