namespace ClippyJobs.Core.Domain.Screening;

/// <summary>The latest assessment of an application, shown in the pipeline.</summary>
public sealed record AssessmentSummary(Guid ScreeningRunId, int Score, Recommendation Recommendation, bool RequiresHumanReview);
