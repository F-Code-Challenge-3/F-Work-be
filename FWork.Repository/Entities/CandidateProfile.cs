namespace FWork.Repository.Entities;

public class CandidateProfile
{
    public Guid AccountId { get; set; }
    public string? Phone { get; set; }
    public string? About { get; set; }
    public string[] Skills { get; set; } = [];
    public string Educations { get; set; } = "[]";
    public string Experiences { get; set; } = "[]";
    public string Projects { get; set; } = "[]";

    public Account Account { get; set; } = null!;
}
