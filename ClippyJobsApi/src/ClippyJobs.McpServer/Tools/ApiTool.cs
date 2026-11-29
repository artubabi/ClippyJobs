using System.Net;
using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Api;
using ModelContextProtocol.Protocol;

namespace ClippyJobs.McpServer.Tools;

/// <summary>
/// Runs API reads for a tool: removes the fields no tool may return and maps every failure to a clear tool error.
/// The deny-list is the second guard; tools that read CV-bearing DTOs also project them through an allow-list (<see cref="Projections"/>).
/// </summary>
public sealed class ApiTool(ClippyJobsApiClient api, ToolResults results)
{
    public ToolResults Results => results;

    /// <summary>CV text and the PDF never leave the server, even if an endpoint returned them (arc42 8.4.5).</summary>
    public static IReadOnlySet<string> ForbiddenFields { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sanitizedText", "extractedText", "cvText", "originalPdf", "pdf", "canaryToken" };

    public async Task<CallToolResult> GetAsync(string tool, string relativePath, CancellationToken cancellationToken, Func<JsonNode?, JsonNode?>? project = null)
    {
        var read = await ReadAsync(tool, relativePath, cancellationToken);
        return read.Error ?? results.Data(tool, (project ?? (body => body))(read.Body));
    }

    /// <summary>One read whose body the tool combines itself: either the body (forbidden fields removed) or the tool error.</summary>
    public async Task<(JsonNode? Body, CallToolResult? Error)> ReadAsync(string tool, string relativePath, CancellationToken cancellationToken)
    {
        var response = await api.GetAsync(relativePath, cancellationToken);
        return response.Outcome switch
        {
            ApiOutcome.Success => (RemoveForbidden(response.Body), null),
            ApiOutcome.TooLarge => (null, results.Error(tool, "upstream_response_too_large", "The API answer is larger than the MCP server accepts. Ask for less.")),
            ApiOutcome.Unavailable => (null, results.Error(tool, "upstream_unavailable", "The ClippyJobs API cannot be reached right now. Try again later.")),
            _ => (null, Failure(tool, response)),
        };
    }

    private CallToolResult Failure(string tool, ApiResponse response)
    {
        var status = (int?)response.Status;
        return response.Status switch
        {
            HttpStatusCode.Unauthorized => results.Error(tool, "auth.unauthenticated", "The API rejected the recruiter's token (missing, invalid or expired). Sign in again.", status),
            HttpStatusCode.Forbidden => results.Error(tool, "auth.forbidden", "The token does not allow this: the recruiter panel data needs a recruiter sign-in.", status),
            HttpStatusCode.NotFound => results.Error(tool, response.ErrorCode ?? "not_found", "Nothing with this id exists, or it is not visible to the recruiter.", status),
            HttpStatusCode.TooManyRequests => results.Error(tool, "rate_limit.exceeded", "The API rate limit was reached. Wait a moment and try again.", status),
            >= HttpStatusCode.InternalServerError => results.Error(tool, "upstream_error", "The ClippyJobs API failed to answer. Try again later.", status),
            _ => results.Error(tool, response.ErrorCode ?? "upstream_rejected", "The API rejected the request.", status),
        };
    }

    private static JsonNode? RemoveForbidden(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var name in obj.Select(property => property.Key).Where(ForbiddenFields.Contains).ToList())
                {
                    obj.Remove(name);
                }

                foreach (var property in obj)
                {
                    RemoveForbidden(property.Value);
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    RemoveForbidden(item);
                }

                break;
        }

        return node;
    }
}
