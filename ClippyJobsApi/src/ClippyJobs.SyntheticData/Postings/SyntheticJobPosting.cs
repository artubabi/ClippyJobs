using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.SyntheticData.Cv;

namespace ClippyJobs.SyntheticData.Postings;

public sealed record SyntheticRequirement(string Description, RequirementKind Kind, int Weight);

public sealed record SyntheticJobPosting(SyntheticRole Role, string Title, string Description, IReadOnlyList<SyntheticRequirement> Requirements);
