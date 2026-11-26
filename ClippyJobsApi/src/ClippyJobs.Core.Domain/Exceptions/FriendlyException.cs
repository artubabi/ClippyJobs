namespace ClippyJobs.Core.Domain.Exceptions;

/// <summary>
/// An expected, user-facing error with a stable, translatable <see cref="Code"/> (e.g. <c>job_posting.not_found</c>)
/// and an HTTP status. The exception message is never shown to users (see arc42 8.7).
/// </summary>
public class FriendlyException : Exception
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    public FriendlyException(string code, int statusCode = 422, IReadOnlyDictionary<string, string[]>? errors = null)
        : base(RequireCode(code))
    {
        Code = code;
        StatusCode = statusCode;
        Errors = errors ?? NoErrors;
    }

    /// <summary>Stable error code, translated by the SPA as <c>errors.&lt;code&gt;</c>.</summary>
    public string Code { get; }

    public int StatusCode { get; }

    /// <summary>Field name to error codes. Empty when the error is not tied to fields.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    private static string RequireCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return code;
    }
}
