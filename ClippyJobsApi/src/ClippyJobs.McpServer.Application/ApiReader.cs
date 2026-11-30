using System.Net;
using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain;

namespace ClippyJobs.McpServer.Application;

/// <summary>One read of the API: either the body (forbidden fields removed) or the tool error.</summary>
public sealed record ApiRead(JsonNode? Body, ToolOutput? Error);

/// <summary>Runs the API reads of a tool: removes the fields no tool may return and maps every failure to a clear tool error (arc42 5.7).</summary>
public sealed class ApiReader(IRecruiterApi api, ToolOutputFactory results)
{
    public async Task<ToolOutput> GetAsync(string tool, string relativePath, CancellationToken cancellationToken, Func<JsonNode?, JsonNode?>? project = null)
    {
        var read = await ReadAsync(tool, relativePath, cancellationToken);
        return read.Error ?? results.Data(tool, (project ?? (body => body))(read.Body));
    }

    public async Task<ApiRead> ReadAsync(string tool, string relativePath, CancellationToken cancellationToken)
    {
        var response = await api.GetAsync(relativePath, cancellationToken);
        return response.Outcome switch
        {
            ApiOutcome.Success => new ApiRead(ForbiddenFieldFilter.Remove(response.Body), null),
            ApiOutcome.TooLarge => new ApiRead(null, ToolOutputFactory.Error(tool, "upstream_response_too_large", "The API answer is larger than the MCP server accepts. Ask for less.")),
            ApiOutcome.Unavailable => new ApiRead(null, ToolOutputFactory.Error(tool, "upstream_unavailable", "The ClippyJobs API cannot be reached right now. Try again later.")),
            _ => new ApiRead(null, Failure(tool, response)),
        };
    }

    private static ToolOutput Failure(string tool, ApiResponse response)
    {
        var status = (int?)response.Status;
        return response.Status switch
        {
            HttpStatusCode.Unauthorized => ToolOutputFactory.Error(tool, "auth.unauthenticated", "The API rejected the recruiter's token (missing, invalid or expired). Sign in again.", status),
            HttpStatusCode.Forbidden => ToolOutputFactory.Error(tool, "auth.forbidden", "The token does not allow this: the recruiter panel data needs a recruiter sign-in.", status),
            HttpStatusCode.NotFound => ToolOutputFactory.Error(tool, response.ErrorCode ?? "not_found", "Nothing with this id exists, or it is not visible to the recruiter.", status),
            HttpStatusCode.TooManyRequests => ToolOutputFactory.Error(tool, "rate_limit.exceeded", "The API rate limit was reached. Wait a moment and try again.", status),
            >= HttpStatusCode.InternalServerError => ToolOutputFactory.Error(tool, "upstream_error", "The ClippyJobs API failed to answer. Try again later.", status),
            _ => ToolOutputFactory.Error(tool, response.ErrorCode ?? "upstream_rejected", "The API rejected the request.", status),
        };
    }
}
