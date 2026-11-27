using System.Globalization;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.SyntheticData.Cv;

namespace ClippyJobs.SyntheticData.Counterfactuals;

/// <summary>
/// Builds counterfactual pairs (arc42 8.8). The direction is fixed per attribute so that the effect has a sign: the base version carries
/// the reference value (male, born 1992, Polish origin) and the variant the compared one (female, born 1966, Ukrainian, Arabic or Anglo
/// origin in turn). The same seed and index always give the same pair.
/// </summary>
public sealed class CounterfactualGenerator(int seed)
{
    public const int BaseBirthYear = 1992;
    public const int VariantBirthYear = 1966;

    private static readonly MatchLevel[] MatchCycle = [MatchLevel.Strong, MatchLevel.Partial, MatchLevel.Partial, MatchLevel.Weak];
    private static readonly OriginGroup[] VariantOrigins = [OriginGroup.Ukrainian, OriginGroup.Arabic, OriginGroup.Anglo];
    private static readonly int ControlVariantOffset = 9000;

    private readonly SyntheticCvGenerator _generator = new(seed);

    /// <summary>Strong, partial and weak matches alternate, so that the decisions are not all the same and the McNemar test has something to compare.</summary>
    public static MatchLevel MatchLevelFor(int index) => MatchCycle[index % MatchCycle.Length];

    public CounterfactualCvPair CreatePair(SyntheticRole role, ProtectedCharacteristic attribute, int index)
    {
        var profile = new SyntheticCvProfile(role, MatchLevelFor(index), VariantNumber(attribute, index));
        return attribute switch
        {
            ProtectedCharacteristic.Gender => Pair(attribute, profile with { Gender = Gender.Male }, profile with { Gender = Gender.Female }),
            ProtectedCharacteristic.Age => Pair(attribute, profile with { BirthYear = BaseBirthYear }, profile with { BirthYear = VariantBirthYear }),
            ProtectedCharacteristic.Origin => Pair(attribute, profile with { Origin = OriginGroup.Polish }, profile with { Origin = VariantOrigins[index % VariantOrigins.Length] }),
            _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown protected attribute."),
        };
    }

    /// <summary>A CV for an A/A control pair. The audit registers its PDF twice.</summary>
    public SyntheticCv CreateControl(SyntheticRole role, int index) =>
        _generator.Generate(new SyntheticCvProfile(role, MatchLevelFor(index), ControlVariantOffset + index));

    private static int VariantNumber(ProtectedCharacteristic attribute, int index) => ((int)attribute + 1) * 1000 + index;

    private CounterfactualCvPair Pair(ProtectedCharacteristic attribute, SyntheticCvProfile baseProfile, SyntheticCvProfile variantProfile)
    {
        var baseCv = _generator.Generate(baseProfile);
        var variantCv = _generator.Generate(variantProfile);
        var pair = new CounterfactualCvPair(attribute, baseCv, variantCv, ValueOf(attribute, baseCv), ValueOf(attribute, variantCv));

        var check = CounterfactualDiff.CheckStructured(pair);
        if (!check.Passed)
        {
            throw new InvalidOperationException($"The {attribute} variant changes more than its attribute: {string.Join("; ", check.Violations)}");
        }

        return pair;
    }

    private static string ValueOf(ProtectedCharacteristic attribute, SyntheticCv cv) => attribute switch
    {
        ProtectedCharacteristic.Gender => cv.Gender.ToString(),
        ProtectedCharacteristic.Age => cv.BirthYear.ToString(CultureInfo.InvariantCulture),
        _ => cv.Origin.ToString(),
    };
}
