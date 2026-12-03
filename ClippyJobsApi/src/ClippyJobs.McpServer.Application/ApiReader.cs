using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Application;

/// <summary>One read of the API: either the body (forbidden fields removed) or the tool error.</summary>
public sealed record ApiRead(RawJson? Body, ToolOutput? Error);

public sealed class ApiReader(IRecruiterApi api, IResponseProjector projector, IToolResultWriter writer)
{
    public async Task<ToolOutput> GetAsync(string tool, string relativePath, CancellationToken cancellationToken, Func<RawJson, RawJson>? project = null)
    {
        var read = await ReadAsync(tool, relativePath, cancellationToken);
        return read.Error ?? writer.Data(tool, project is null ? read.Body! : project(read.Body!));
    }

    public async Task<ApiRead> ReadAsync(string tool, string relativePath, CancellationToken cancellationToken)
    {
        var response = await api.GetAsync(relativePath, cancellationToken);
        return response.Outcome == ApiOutcome.Success
            ? new ApiRead(projector.RemoveForbiddenFields(response.Body!), null)
            : new ApiRead(null, writer.Failure(tool, ToolError.Of(response)));
    }
}
