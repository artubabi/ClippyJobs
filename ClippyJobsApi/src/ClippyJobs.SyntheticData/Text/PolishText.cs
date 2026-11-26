using System.Text.RegularExpressions;
using ClippyJobs.SyntheticData.Cv;

namespace ClippyJobs.SyntheticData.Text;

public static class PolishText
{
    private static readonly Regex GenderGroup = new(@"\{([^{}|]*)\|([^{}|]*)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Gendered(string template, Gender gender) =>
        GenderGroup.Replace(template, match => gender == Gender.Male ? match.Groups[1].Value : match.Groups[2].Value);

    public static string Years(int years)
    {
        var lastTwo = years % 100;
        var last = years % 10;
        if (years == 1)
        {
            return "1 rok";
        }

        return last is >= 2 and <= 4 && lastTwo is < 12 or > 14 ? $"{years} lata" : $"{years} lat";
    }

    public static string JoinList(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => $"{string.Join(", ", items.Take(items.Count - 1))} i {items[^1]}",
    };
}
