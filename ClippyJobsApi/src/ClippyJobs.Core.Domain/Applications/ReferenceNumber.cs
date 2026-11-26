using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ClippyJobs.Core.Domain.Applications;

public sealed record ReferenceNumber
{
    public const int Length = 10;

    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private static readonly Regex Pattern = new("^[0-9A-HJKMNP-TV-Z]{10}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private ReferenceNumber(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static ReferenceNumber Generate() => new(new string(RandomNumberGenerator.GetItems<char>(Alphabet, Length)));

    public static ReferenceNumber Parse(string value) =>
        Pattern.IsMatch(value) ? new ReferenceNumber(value) : throw new ArgumentException("Not a valid reference number.", nameof(value));

    public override string ToString() => Value;
}
