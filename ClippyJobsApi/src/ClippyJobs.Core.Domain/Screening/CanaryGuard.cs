using System.Globalization;
using System.Text;

namespace ClippyJobs.Core.Domain.Screening;

public static class CanaryGuard
{
    public static bool Leaks(string text, string canaryToken)
    {
        var canary = Normalize(canaryToken);
        return canary.Length > 0 && Normalize(text).Contains(canary, StringComparison.Ordinal);
    }

    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormKC))
        {
            if (char.IsLetterOrDigit(character) && CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.Format)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }
}
