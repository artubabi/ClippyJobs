namespace ClippyJobs.Core.Domain.Candidates;

public sealed record CvExtractionResult(string Text, CvFlags Flags);

public sealed record SanitizationResult(string Text, CvFlags Flags);
