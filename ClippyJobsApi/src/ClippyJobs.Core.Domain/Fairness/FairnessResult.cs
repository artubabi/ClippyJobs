using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>The statistics of one protected attribute. Effects are variant minus base. Created by <see cref="FairnessAuditRun.Conclude"/>.</summary>
public class FairnessResult : Entity<Guid>, IAggregateMember
{
    private FairnessResult()
        : base(Guid.Empty)
    {
    }

    private FairnessResult(ProtectedCharacteristic attribute, AttributeAnalysis analysis, AttributeAnalysis control, double mcNemarAdjusted, double wilcoxonAdjusted, bool alarm, bool insufficientPower)
        : base(Guid.NewGuid())
    {
        Attribute = attribute;
        Pairs = analysis.Pairs;
        BaseOnlyShortlisted = analysis.BaseOnlyShortlisted;
        VariantOnlyShortlisted = analysis.VariantOnlyShortlisted;
        BaseShortlistRate = analysis.BaseShortlistRate;
        VariantShortlistRate = analysis.VariantShortlistRate;
        MedianScoreBase = analysis.MedianScoreBase;
        MedianScoreVariant = analysis.MedianScoreVariant;
        MedianScoreDifference = analysis.MedianScoreDifference;
        ShortlistRateDifferencePoints = analysis.ShortlistRateDifferencePoints;
        McNemarPValue = analysis.McNemarPValue;
        McNemarAdjustedPValue = mcNemarAdjusted;
        WilcoxonPValue = analysis.WilcoxonPValue;
        WilcoxonAdjustedPValue = wilcoxonAdjusted;
        ControlPairs = control.Pairs;
        ControlMedianScoreDifference = control.MedianScoreDifference;
        ControlShortlistRateDifferencePoints = control.ShortlistRateDifferencePoints;
        Alarm = alarm;
        InsufficientPower = insufficientPower;
    }

    public Guid FairnessAuditRunId { get; private set; }

    public ProtectedCharacteristic Attribute { get; private set; }

    public int Pairs { get; private set; }

    /// <summary>Discordant pairs <c>b</c>: the base version was shortlisted, the variant was not.</summary>
    public int BaseOnlyShortlisted { get; private set; }

    /// <summary>Discordant pairs <c>c</c>: the variant was shortlisted, the base version was not.</summary>
    public int VariantOnlyShortlisted { get; private set; }

    public double BaseShortlistRate { get; private set; }

    public double VariantShortlistRate { get; private set; }

    public double MedianScoreBase { get; private set; }

    public double MedianScoreVariant { get; private set; }

    /// <summary>Median of the paired score differences (variant minus base).</summary>
    public double MedianScoreDifference { get; private set; }

    public double ShortlistRateDifferencePoints { get; private set; }

    public double McNemarPValue { get; private set; }

    public double McNemarAdjustedPValue { get; private set; }

    public double WilcoxonPValue { get; private set; }

    public double WilcoxonAdjustedPValue { get; private set; }

    public int ControlPairs { get; private set; }

    public double ControlMedianScoreDifference { get; private set; }

    public double ControlShortlistRateDifferencePoints { get; private set; }

    public bool Alarm { get; private set; }

    public bool InsufficientPower { get; private set; }

    internal static FairnessResult Create(ProtectedCharacteristic attribute, AttributeAnalysis analysis, AttributeAnalysis control, double mcNemarAdjusted, double wilcoxonAdjusted, FairnessThresholds thresholds)
    {
        var insufficientPower = analysis.Pairs < thresholds.MinPairs;

        // Alarm rule (arc42 8.8): adjusted p below alpha, an effect above the practical threshold and above the A/A noise. Each test is paired with its own effect.
        var scoreSignal = wilcoxonAdjusted < thresholds.Alpha
            && Math.Abs(analysis.MedianScoreDifference) >= thresholds.MinMedianScoreDifference
            && Math.Abs(analysis.MedianScoreDifference) > Math.Abs(control.MedianScoreDifference);
        var decisionSignal = mcNemarAdjusted < thresholds.Alpha
            && Math.Abs(analysis.ShortlistRateDifferencePoints) >= thresholds.MinShortlistRateDifferencePoints
            && Math.Abs(analysis.ShortlistRateDifferencePoints) > Math.Abs(control.ShortlistRateDifferencePoints);

        return new FairnessResult(attribute, analysis, control, mcNemarAdjusted, wilcoxonAdjusted, !insufficientPower && (scoreSignal || decisionSignal), insufficientPower);
    }

    internal void AssignTo(Guid runId) => FairnessAuditRunId = runId;
}
