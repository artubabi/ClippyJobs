using System.Net;
using System.Text.Json.Nodes;

namespace ClippyJobs.McpServer.Domain;

public enum ApiOutcome
{
    Success,
    Failed,
    TooLarge,
    Unavailable,
}

/// <summary>The answer of one API call: the JSON body on success, otherwise the status and the API's error code (never its full body).</summary>
public sealed record ApiResponse(ApiOutcome Outcome, HttpStatusCode? Status, JsonNode? Body, string? ErrorCode)
{
    public static ApiResponse Unavailable { get; } = new(ApiOutcome.Unavailable, null, null, null);
}
