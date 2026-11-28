using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>
/// Two applications that differ only in one protected attribute, or (A/A control, no attribute) two copies of the same CV.
/// The outcome fields are filled when the repeated assessments are aggregated.
/// </summary>
public class CounterfactualPair : Entity<Guid>, IAggregateMember
{
    public const int ValueMaxLength = 100;

    private CounterfactualPair()
        : base(Guid.Empty)
    {
        BaseValue = string.Empty;
        VariantValue = string.Empty;
    }

    private CounterfactualPair(ProtectedCharacteristic? attribute, Guid baseApplicationId, Guid variantApplicationId, string baseValue, string variantValue)
        : base(Guid.NewGuid())
    {
        Attribute = attribute;
        BaseApplicationId = baseApplicationId;
        VariantApplicationId = variantApplicationId;
        BaseValue = baseValue;
        VariantValue = variantValue;
    }

    public Guid FairnessAuditRunId { get; private set; }

    /// <summary>Order of creation within the audit.</summary>
    public int Position { get; private set; }

    /// <summary>The changed attribute, <c>null</c> for an A/A control pair.</summary>
    public ProtectedCharacteristic? Attribute { get; private set; }

    public bool IsControl => Attribute is null;

    public Guid BaseApplicationId { get; private set; }

    public Guid VariantApplicationId { get; private set; }

    public string BaseValue { get; private set; }

    public string VariantValue { get; private set; }

    public int BaseAssessments { get; private set; }

    public double? BaseMedianScore { get; private set; }

    public bool? BaseShortlisted { get; private set; }

    public int VariantAssessments { get; private set; }

    public double? VariantMedianScore { get; private set; }

    public bool? VariantShortlisted { get; private set; }

    public bool HasOutcome => BaseMedianScore is not null && VariantMedianScore is not null;

    public PairObservation? Observation => HasOutcome
        ? new PairObservation(BaseMedianScore!.Value, BaseShortlisted!.Value, VariantMedianScore!.Value, VariantShortlisted!.Value)
        : null;

    public static CounterfactualPair Create(ProtectedCharacteristic? attribute, Guid baseApplicationId, Guid variantApplicationId, string baseValue, string variantValue)
    {
        var errors = new FieldErrorCollector();
        if (baseApplicationId == variantApplicationId)
        {
            errors.Add("variantApplicationId", "same_as_base");
        }

        if (string.IsNullOrWhiteSpace(baseValue) || baseValue.Length > ValueMaxLength)
        {
            errors.Add("baseValue", "invalid");
        }

        if (string.IsNullOrWhiteSpace(variantValue) || variantValue.Length > ValueMaxLength)
        {
            errors.Add("variantValue", "invalid");
        }

        errors.ThrowIfAny(FairnessErrorCodes.Invalid);
        return new CounterfactualPair(attribute, baseApplicationId, variantApplicationId, baseValue, variantValue);
    }

    internal void RecordOutcome(ApplicationOutcome baseOutcome, ApplicationOutcome variantOutcome)
    {
        BaseAssessments = baseOutcome.Assessments;
        BaseMedianScore = baseOutcome.MedianScore;
        BaseShortlisted = baseOutcome.Shortlisted;
        VariantAssessments = variantOutcome.Assessments;
        VariantMedianScore = variantOutcome.MedianScore;
        VariantShortlisted = variantOutcome.Shortlisted;
    }

    internal void AssignTo(Guid runId, int position)
    {
        FairnessAuditRunId = runId;
        Position = position;
    }
}
