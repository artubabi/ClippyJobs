using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.JobPostings;

public sealed record CreateJobPostingRequest(string? Title, string? Description);

public sealed record UpdateJobPostingRequest(string? Title, string? Description);

public sealed record AddRequirementRequest(string? Description, RequirementKind? Kind, int Weight);
