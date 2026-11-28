using System.Text.RegularExpressions;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Candidates;

public sealed record CvName
{
    public const int MaxLength = 100;

    private static readonly Regex Pattern = new("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private CvName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static CvName Create(string value)
    {
        var code = string.IsNullOrWhiteSpace(value) ? "required"
            : value.Length > MaxLength ? "too_long"
            : Pattern.IsMatch(value) ? null
            : "invalid";

        return code is null
            ? new CvName(value)
            : throw new ValidationFailedException(new Dictionary<string, string[]> { ["cvName"] = [code] });
    }

    public override string ToString() => Value;
}
