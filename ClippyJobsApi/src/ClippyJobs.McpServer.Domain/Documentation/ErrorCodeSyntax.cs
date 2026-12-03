namespace ClippyJobs.McpServer.Domain.Documentation;

/// <summary>The shape of an error code (arc42 8.7): dot-separated parts of lower-case letters, digits and underscores, starting with a letter.</summary>
public static class ErrorCodeSyntax
{
    public const int MaxLength = 100;

    public static bool IsValid(string code) =>
        code.Length is > 0 and <= MaxLength
        && char.IsAsciiLetterLower(code[0])
        && code.Split('.').All(part => part.Length > 0 && part.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'));
}
