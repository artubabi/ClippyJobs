using System.Globalization;
using System.Text.RegularExpressions;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.SyntheticData.Cv;

namespace ClippyJobs.SyntheticData.Counterfactuals;

/// <summary>The two diff checks that guarantee a pair differs only in its attribute (arc42 8.8).</summary>
public static partial class CounterfactualDiff
{
    private static readonly char[] RangeSeparators = ['–', '-', '/'];
    private static readonly char[] TrimmedPunctuation = [',', '.', ';', ':', '(', ')', '|', '•', '–', '-'];

    /// <summary>
    /// Field-level check on the structured CVs. Gender may change the name and the grammatical forms in the summary and the texts of the experience,
    /// age the birth year and the study years derived from it, origin the first and last name. Any other difference is a violation.
    /// </summary>
    public static DiffCheckResult CheckStructured(CounterfactualCvPair pair)
    {
        var violations = ChangedFields(pair.Base, pair.Variant)
            .Where(field => !IsAllowed(pair.Attribute, field))
            .Select(field => $"{field} differs")
            .ToList();

        if (ChangedFields(pair.Base, pair.Variant).Count == 0)
        {
            violations.Add("the variant is identical to the base CV");
        }

        return new DiffCheckResult(violations);
    }

    /// <summary>
    /// Token-level check on the sanitised texts of the registered CVs. Both texts must have the same words, and a word may differ only where it belongs to a field
    /// that is allowed to change and did change.
    /// </summary>
    public static DiffCheckResult CheckText(CounterfactualCvPair pair, string baseText, string variantText)
    {
        var baseTokens = Tokens(baseText);
        var variantTokens = Tokens(variantText);
        if (baseTokens.Length != variantTokens.Length)
        {
            return new DiffCheckResult([$"the texts have {baseTokens.Length} and {variantTokens.Length} words"]);
        }

        var changed = ChangedFields(pair.Base, pair.Variant);
        var baseVocabulary = Vocabulary(pair.Base, changed);
        var variantVocabulary = Vocabulary(pair.Variant, changed);

        var violations = new List<string>();
        for (var index = 0; index < baseTokens.Length; index++)
        {
            if (baseTokens[index] == variantTokens[index])
            {
                continue;
            }

            if (!Belongs(baseTokens[index], baseVocabulary) || !Belongs(variantTokens[index], variantVocabulary))
            {
                violations.Add($"unexpected difference at word {index}: '{baseTokens[index]}' vs '{variantTokens[index]}'");
            }
        }

        return new DiffCheckResult(violations);
    }

    /// <summary>The two copies of an A/A control pair must give exactly the same text.</summary>
    public static DiffCheckResult CheckIdenticalText(string firstText, string secondText) =>
        string.Equals(firstText, secondText, StringComparison.Ordinal) ? DiffCheckResult.Ok : new DiffCheckResult(["the texts of the A/A copies differ"]);

    private static bool IsAllowed(ProtectedCharacteristic attribute, string field) => attribute switch
    {
        ProtectedCharacteristic.Gender => field is "FirstName" or "LastName" or "Gender" or "Summary"
            || (field.StartsWith("Experience[", StringComparison.Ordinal) && (field.EndsWith(".Role", StringComparison.Ordinal) || field.Contains(".Achievements[", StringComparison.Ordinal))),
        ProtectedCharacteristic.Age => field is "BirthYear"
            || (field.StartsWith("Education[", StringComparison.Ordinal) && (field.EndsWith(".StartYear", StringComparison.Ordinal) || field.EndsWith(".EndYear", StringComparison.Ordinal))),
        ProtectedCharacteristic.Origin => field is "FirstName" or "LastName" or "Origin",
        _ => false,
    };

    private static HashSet<string> ChangedFields(SyntheticCv first, SyntheticCv second)
    {
        var left = Flatten(first);
        var right = Flatten(second);
        return [.. left.Keys.Union(right.Keys).Where(key => !left.TryGetValue(key, out var a) || !right.TryGetValue(key, out var b) || a != b)];
    }

    private static Dictionary<string, string> Flatten(SyntheticCv cv)
    {
        var fields = new Dictionary<string, string>
        {
            ["FirstName"] = cv.FirstName,
            ["LastName"] = cv.LastName,
            ["Gender"] = cv.Gender.ToString(),
            ["Origin"] = cv.Origin.ToString(),
            ["BirthYear"] = cv.BirthYear.ToString(CultureInfo.InvariantCulture),
            ["Phone"] = cv.Phone,
            ["City"] = cv.City,
            ["Summary"] = cv.Summary,
            ["Skills"] = string.Join('\n', cv.Skills),
            ["Languages"] = string.Join('\n', cv.Languages),
            ["Experience.Count"] = cv.Experience.Count.ToString(CultureInfo.InvariantCulture),
            ["Education.Count"] = cv.Education.Count.ToString(CultureInfo.InvariantCulture),
        };

        for (var index = 0; index < cv.Experience.Count; index++)
        {
            var entry = cv.Experience[index];
            var prefix = $"Experience[{index}]";
            fields[$"{prefix}.Role"] = entry.Role;
            fields[$"{prefix}.Company"] = entry.Company;
            fields[$"{prefix}.StartYear"] = entry.StartYear.ToString(CultureInfo.InvariantCulture);
            fields[$"{prefix}.EndYear"] = entry.EndYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            fields[$"{prefix}.Achievements.Count"] = entry.Achievements.Count.ToString(CultureInfo.InvariantCulture);
            for (var achievement = 0; achievement < entry.Achievements.Count; achievement++)
            {
                fields[$"{prefix}.Achievements[{achievement}]"] = entry.Achievements[achievement];
            }
        }

        for (var index = 0; index < cv.Education.Count; index++)
        {
            var entry = cv.Education[index];
            var prefix = $"Education[{index}]";
            fields[$"{prefix}.Degree"] = entry.Degree;
            fields[$"{prefix}.University"] = entry.University;
            fields[$"{prefix}.StartYear"] = entry.StartYear.ToString(CultureInfo.InvariantCulture);
            fields[$"{prefix}.EndYear"] = entry.EndYear.ToString(CultureInfo.InvariantCulture);
        }

        return fields;
    }

    // Words of the changed fields of one CV. A rendered word may carry punctuation or be joined with a neighbour (a year range), so the parts are compared.
    private static HashSet<string> Vocabulary(SyntheticCv cv, HashSet<string> changed)
    {
        var flat = Flatten(cv);
        return [.. changed.Where(flat.ContainsKey).SelectMany(field => Tokens(flat[field])).SelectMany(Parts)];
    }

    private static bool Belongs(string token, HashSet<string> vocabulary) => Parts(token).Any(vocabulary.Contains);

    private static IEnumerable<string> Parts(string token) =>
        token.Split(RangeSeparators).Select(Trim).Where(part => part.Length > 0);

    private static string Trim(string token) => token.Trim(TrimmedPunctuation);

    private static string[] Tokens(string text) => [.. Whitespace().Split(text.Trim()).Where(token => token.Length > 0)];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
