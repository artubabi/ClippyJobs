using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Jobs;

public class JobRequirement : Entity<Guid>, IAggregateMember
{
    public const int DescriptionMaxLength = 500;
    public const int MinWeight = 1;
    public const int MaxWeight = 5;

    private JobRequirement()
        : base(Guid.Empty)
    {
        Description = string.Empty;
    }

    internal JobRequirement(Guid jobPostingId, string description, RequirementKind kind, int weight, int position)
        : base(Guid.NewGuid())
    {
        JobPostingId = jobPostingId;
        Description = description;
        Kind = kind;
        Weight = weight;
        Position = position;
    }

    public Guid JobPostingId { get; private set; }

    public string Description { get; private set; }

    public RequirementKind Kind { get; private set; }

    public int Weight { get; private set; }

    public int Position { get; private set; }
}
