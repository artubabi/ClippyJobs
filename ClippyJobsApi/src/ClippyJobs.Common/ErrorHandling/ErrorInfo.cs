namespace ClippyJobs.Common.ErrorHandling;

public sealed record ErrorInfo(
    string Code,
    int StatusCode,
    IReadOnlyDictionary<string, string[]>? Errors = null);
