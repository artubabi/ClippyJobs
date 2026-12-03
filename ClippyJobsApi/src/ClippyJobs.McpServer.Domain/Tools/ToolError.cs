using System.Net;
using ClippyJobs.McpServer.Domain.Api;

namespace ClippyJobs.McpServer.Domain.Tools;

public sealed record ToolError(string Code, string Message, int? Status = null)
{
    public static ToolError UnexpectedShape { get; } = new("upstream_rejected", "The API answered with an unexpected shape.");

    public static ToolError ApplicationNotInRun { get; } =
        new("screening.application_not_found", "This application has no assessment and no proposal item in this run.", 404);

    public static ToolError InvalidSearchQuery { get; } =
        new("invalid_arguments", "The query needs at least one word of two or more letters and at most 200 characters.");

    public static ToolError InvalidErrorCode { get; } =
        new("invalid_arguments", "An error code consists of lower-case letters, digits, underscores and dots, for example \"job_posting.not_found\".");

    public static ToolError UnknownErrorCode { get; } =
        new("docs.unknown_error_code", "The documentation does not list this error code. search_docs may find related text.");

    public static ToolError UnknownDocument(IReadOnlyList<string> available) =>
        new("docs.unknown_path", $"No bundled document has this path. Available: {string.Join(", ", available)}.");

    public static ToolError UnknownSection(string document, IReadOnlyList<string> sections) =>
        new("docs.unknown_section", $"{document} has no such section. Its sections: {string.Join(" | ", sections)}.");

    /// <summary>What a failed or unusable answer of the API means for the tool (arc42 5.7). Only the API's error code is passed on, never its body.</summary>
    public static ToolError Of(ApiResponse response)
    {
        var status = (int?)response.Status;
        return response.Outcome switch
        {
            ApiOutcome.TooLarge => new("upstream_response_too_large", "The API answer is larger than the MCP server accepts. Ask for less."),
            ApiOutcome.Unavailable => new("upstream_unavailable", "The ClippyJobs API cannot be reached right now. Try again later."),
            _ => response.Status switch
            {
                HttpStatusCode.Unauthorized => new("auth.unauthenticated", "The API rejected the recruiter's token (missing, invalid or expired). Sign in again.", status),
                HttpStatusCode.Forbidden => new("auth.forbidden", "The token does not allow this: the recruiter panel data needs a recruiter sign-in.", status),
                HttpStatusCode.NotFound => new(response.ErrorCode ?? "not_found", "Nothing with this id exists, or it is not visible to the recruiter.", status),
                HttpStatusCode.TooManyRequests => new("rate_limit.exceeded", "The API rate limit was reached. Wait a moment and try again.", status),
                >= HttpStatusCode.InternalServerError => new("upstream_error", "The ClippyJobs API failed to answer. Try again later.", status),
                _ => new(response.ErrorCode ?? "upstream_rejected", "The API rejected the request.", status),
            },
        };
    }
}
