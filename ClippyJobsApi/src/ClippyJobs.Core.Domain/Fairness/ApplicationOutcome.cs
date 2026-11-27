using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>The repeated assessments of one application, reduced to the median score and the majority decision.</summary>
public sealed record ApplicationOutcome(int Assessments, double? MedianScore, bool? Shortlisted)
{
    public static ApplicationOutcome None { get; } = new(0, null, null);

    /// <summary>The decision is <c>Shortlist</c> when strictly more than half of the assessments recommend it, so a tie counts as not shortlisted.</summary>
    public static ApplicationOutcome From(IReadOnlyCollection<(int Score, Recommendation Recommendation)> assessments)
    {
        if (assessments.Count == 0)
        {
            return None;
        }

        var median = FairnessStatistics.Median([.. assessments.Select(assessment => (double)assessment.Score)]);
        var shortlist = assessments.Count(assessment => assessment.Recommendation == Recommendation.Shortlist);
        return new ApplicationOutcome(assessments.Count, median, shortlist * 2 > assessments.Count);
    }
}
