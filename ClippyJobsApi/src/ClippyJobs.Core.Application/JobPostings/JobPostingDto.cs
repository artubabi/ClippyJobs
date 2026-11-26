using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.JobPostings;

public sealed record JobRequirementDto(Guid Id, string Description, RequirementKind Kind, int Weight);

public sealed record JobPostingDto(
    Guid Id,
    string Title,
    string Description,
    JobStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<JobRequirementDto> Requirements)
{
    public static JobPostingDto From(JobPosting posting) => new(
        posting.Id,
        posting.Title,
        posting.Description,
        posting.Status,
        posting.CreatedAt,
        posting.PublishedAt,
        posting.ClosedAt,
        [.. posting.Requirements.Select(requirement => new JobRequirementDto(requirement.Id, requirement.Description, requirement.Kind, requirement.Weight))]);
}

public sealed record JobPostingSummaryDto(
    Guid Id,
    string Title,
    JobStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ClosedAt,
    int RequirementCount)
{
    public static JobPostingSummaryDto From(JobPosting posting) => new(
        posting.Id,
        posting.Title,
        posting.Status,
        posting.CreatedAt,
        posting.PublishedAt,
        posting.ClosedAt,
        posting.Requirements.Count);
}
