namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>Decision thresholds of the alarm rule. Defaults: arc42 8.8.</summary>
public sealed record FairnessThresholds(double Alpha, double MinMedianScoreDifference, double MinShortlistRateDifferencePoints, int MinPairs)
{
    public static FairnessThresholds Default { get; } = new(0.05, 5, 10, 30);
}
