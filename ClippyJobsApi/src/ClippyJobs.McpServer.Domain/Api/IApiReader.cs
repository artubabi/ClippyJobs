using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Domain.Api;

/// <summary>One read of the API: either the body (forbidden fields removed) or the tool error.</summary>
public sealed record ApiRead(RawJson? Body, ToolOutput? Error);

/// <summary>Reads one API path for a tool: the body with the forbidden fields removed, or the failure the domain maps the answer to.</summary>
public interface IApiReader
{
    Task<ToolOutput> GetAsync(string tool, string relativePath, CancellationToken cancellationToken, Func<RawJson, RawJson>? project = null);

    Task<ApiRead> ReadAsync(string tool, string relativePath, CancellationToken cancellationToken);
}
