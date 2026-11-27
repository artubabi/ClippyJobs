using System.Globalization;
using ClippyJobs.Core.Domain.Fairness;

namespace ClippyJobs.FairnessAudit;

public sealed record AuditRequest(
    Guid PostingId,
    IReadOnlyList<ProtectedCharacteristic> Attributes,
    int PairsPerAttribute,
    int Repetitions,
    int ControlPairs,
    int Seed)
{
    public const int DefaultPairs = 30;
    public const int DefaultRepetitions = 5;
    public const int DefaultControlPairs = 10;
    public const int DefaultSeed = 42;

    public const string Usage =
        "Usage: ClippyJobs.FairnessAudit --posting <id> [--attributes gender,age,origin] [--pairs 30] [--repetitions 5] [--control-pairs 10] [--seed 42]";

    /// <summary>Parses the command line. Returns <c>null</c> and an error message when it is invalid.</summary>
    public static AuditRequest? Parse(IReadOnlyList<string> args, out string? error)
    {
        error = null;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Count; index += 2)
        {
            if (!args[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= args.Count)
            {
                error = $"Invalid argument '{args[index]}'.";
                return null;
            }

            values[args[index][2..]] = args[index + 1];
        }

        if (!values.TryGetValue("posting", out var posting) || !Guid.TryParse(posting, out var postingId))
        {
            error = "--posting <id> is required and must be a GUID.";
            return null;
        }

        var attributes = new List<ProtectedCharacteristic>();
        foreach (var name in (values.GetValueOrDefault("attributes") ?? "gender,age,origin").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<ProtectedCharacteristic>(name, ignoreCase: true, out var attribute) || !Enum.IsDefined(attribute))
            {
                error = $"Unknown attribute '{name}'. Use gender, age or origin.";
                return null;
            }

            attributes.Add(attribute);
        }

        if (!TryInt(values, "pairs", DefaultPairs, out var pairs, out error)
            || !TryInt(values, "repetitions", DefaultRepetitions, out var repetitions, out error)
            || !TryInt(values, "control-pairs", DefaultControlPairs, out var controlPairs, out error)
            || !TryInt(values, "seed", DefaultSeed, out var seed, out error))
        {
            return null;
        }

        return new AuditRequest(postingId, [.. attributes.Distinct()], pairs, repetitions, controlPairs, seed);
    }

    private static bool TryInt(Dictionary<string, string> values, string name, int fallback, out int result, out string? error)
    {
        error = null;
        if (!values.TryGetValue(name, out var text))
        {
            result = fallback;
            return true;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
        {
            return true;
        }

        error = $"--{name} must be a whole number.";
        return false;
    }
}
