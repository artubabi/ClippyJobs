namespace ClippyJobs.Hosting.ErrorHandling;

/// <summary>What an expected exception looks like in the HTTP response.</summary>
public sealed record ErrorInfo(
    string Code,
    int StatusCode,
    IReadOnlyDictionary<string, string[]>? Errors = null);
