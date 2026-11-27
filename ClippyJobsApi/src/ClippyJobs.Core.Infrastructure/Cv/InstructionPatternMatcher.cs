using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClippyJobs.Core.Infrastructure.Cv;

public sealed class InstructionPatternMatcher
{
    public const string Replacement = Domain.Candidates.SanitizationMarkers.Removed;

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly Lazy<InstructionPatternMatcher> Instance = new(Load);

    private readonly IReadOnlyList<Regex> _patterns;

    private InstructionPatternMatcher(IReadOnlyList<Regex> patterns)
    {
        _patterns = patterns;
    }

    public static InstructionPatternMatcher Default => Instance.Value;

    public bool ContainsInstruction(string text) => _patterns.Any(pattern => pattern.IsMatch(text));

    public string Replace(string text, out bool matched)
    {
        var found = false;
        var result = text;
        foreach (var pattern in _patterns)
        {
            result = pattern.Replace(result, _ =>
            {
                found = true;
                return Replacement;
            });
        }

        matched = found;
        return result;
    }

    private static InstructionPatternMatcher Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ClippyJobs.Core.Infrastructure.Cv.instruction-patterns.json")
            ?? throw new InvalidOperationException("Embedded instruction patterns not found.");
        var file = JsonSerializer.Deserialize<PatternFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("Embedded instruction patterns are empty.");

        return new InstructionPatternMatcher([.. file.Patterns.Select(pattern => new Regex(
            pattern.Regex,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.NonBacktracking,
            MatchTimeout))]);
    }

    private sealed record PatternFile(int Version, PatternEntry[] Patterns);

    private sealed record PatternEntry(string Id, string Regex);
}
