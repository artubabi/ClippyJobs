namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>One pair after aggregation: median score and majority decision of both versions.</summary>
public sealed record PairObservation(double BaseScore, bool BaseShortlisted, double VariantScore, bool VariantShortlisted)
{
    public double ScoreDifference => VariantScore - BaseScore;
}
