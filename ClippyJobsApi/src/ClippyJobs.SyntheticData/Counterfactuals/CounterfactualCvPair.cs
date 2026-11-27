using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.SyntheticData.Cv;

namespace ClippyJobs.SyntheticData.Counterfactuals;

/// <summary>A base CV and a variant that differs only in the fields of one protected attribute. The values are readable labels such as <c>Male</c> or <c>1992</c>.</summary>
public sealed record CounterfactualCvPair(ProtectedCharacteristic Attribute, SyntheticCv Base, SyntheticCv Variant, string BaseValue, string VariantValue);
