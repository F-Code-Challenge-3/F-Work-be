namespace FWork.Repository.Entities;

public class JobRequirement
{
    public Guid JobRequirementId { get; set; }
    public Guid JobId { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public short SortOrder { get; set; }

    public Job Job { get; set; } = null!;
}
