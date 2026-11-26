using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClippyJobs.Core.Domain.Candidates;

namespace ClippyJobs.Core.Infrastructure.Cv;

public sealed class RuleBasedCvSanitizer : ICvSanitizer
{
    private static readonly Regex Spaces = new("[^\\S\\n]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SpacesAroundNewlines = new("[^\\S\\n]*\\n[^\\S\\n]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex BlankLines = new("\\n{3,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public SanitizationResult Sanitize(string text)
    {
        var flags = CvFlags.None;

        var visible = RemoveInvisibleCharacters(text, out var removedInvisible);
        if (removedInvisible)
        {
            flags |= CvFlags.InvisibleCharacters;
        }

        var normalised = visible.Normalize(NormalizationForm.FormKC);
        var withoutInstructions = InstructionPatternMatcher.Default.Replace(normalised, out var matched);
        if (matched)
        {
            flags |= CvFlags.InstructionPattern;
        }

        return new SanitizationResult(CollapseWhitespace(withoutInstructions), flags);
    }

    private static string RemoveInvisibleCharacters(string text, out bool removed)
    {
        removed = false;
        var result = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.Format:
                    removed = true;
                    break;
                case UnicodeCategory.Control when rune.Value is not ('\t' or '\n' or '\r' or '\f' or '\v'):
                    removed = true;
                    break;
                case UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator:
                    result.Append('\n');
                    break;
                default:
                    result.Append(rune.ToString());
                    break;
            }
        }

        return result.ToString();
    }

    private static string CollapseWhitespace(string text)
    {
        var unified = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\f', '\n').Replace('\v', '\n');
        var collapsed = Spaces.Replace(unified, " ");
        collapsed = SpacesAroundNewlines.Replace(collapsed, "\n");
        collapsed = BlankLines.Replace(collapsed, "\n\n");
        return collapsed.Trim();
    }
}
