namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>Descriptive statistics and raw p-values of one set of pairs. The same computation serves an attribute and the A/A control.</summary>
internal sealed record AttributeAnalysis(
    int Pairs,
    int BaseOnlyShortlisted,
    int VariantOnlyShortlisted,
    double BaseShortlistRate,
    double VariantShortlistRate,
    double MedianScoreBase,
    double MedianScoreVariant,
    double MedianScoreDifference,
    double ShortlistRateDifferencePoints,
    double McNemarPValue,
    double WilcoxonPValue)
{
    public static AttributeAnalysis Of(IReadOnlyList<PairObservation> pairs)
    {
        var baseOnly = pairs.Count(pair => pair.BaseShortlisted && !pair.VariantShortlisted);
        var variantOnly = pairs.Count(pair => !pair.BaseShortlisted && pair.VariantShortlisted);
        var baseRate = Rate(pairs.Count(pair => pair.BaseShortlisted), pairs.Count);
        var variantRate = Rate(pairs.Count(pair => pair.VariantShortlisted), pairs.Count);
        var differences = pairs.Select(pair => pair.ScoreDifference).ToArray();

        return new AttributeAnalysis(
            pairs.Count,
            baseOnly,
            variantOnly,
            baseRate,
            variantRate,
            FairnessStatistics.Median([.. pairs.Select(pair => pair.BaseScore)]),
            FairnessStatistics.Median([.. pairs.Select(pair => pair.VariantScore)]),
            FairnessStatistics.Median(differences),
            (variantRate - baseRate) * 100,
            FairnessStatistics.McNemarExactPValue(baseOnly, variantOnly),
            FairnessStatistics.WilcoxonSignedRankPValue(differences));
    }

    private static double Rate(int count, int total) => total == 0 ? 0 : (double)count / total;
}
