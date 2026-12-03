namespace ClippyJobs.McpServer.Domain.Documentation;

/// <summary>How many characters of a document one result may carry. JSON escaping makes the result longer than the text, so a text that does not fit is cut shorter, down to a floor.</summary>
public sealed record ExcerptBudget(int Characters)
{
    private const int EnvelopeReserve = 2000;
    private const int MinCharacters = 1000;

    public bool CanShrink => Characters > MinCharacters;

    public static ExcerptBudget For(int maxResultCharacters) => new(maxResultCharacters - EnvelopeReserve);

    public ExcerptBudget Shrink() => new(Math.Max(MinCharacters, Characters * 3 / 4));
}
