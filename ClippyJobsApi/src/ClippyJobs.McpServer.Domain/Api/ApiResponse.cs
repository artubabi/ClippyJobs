using System.Net;

namespace ClippyJobs.McpServer.Domain.Api;

public enum ApiOutcome
{
    Success,
    Failed,
    TooLarge,
    Unavailable,
}

/// <summary>The answer of one API call: the JSON text on success, otherwise the status and the API's error code (never its full body).</summary>
public sealed record ApiResponse(ApiOutcome Outcome, HttpStatusCode? Status, RawJson? Body, string? ErrorCode)
{
    public static ApiResponse Unavailable { get; } = new(ApiOutcome.Unavailable, null, null, null);

    public static ApiResponse Unauthenticated { get; } = new(ApiOutcome.Failed, HttpStatusCode.Unauthorized, null, null);
}
