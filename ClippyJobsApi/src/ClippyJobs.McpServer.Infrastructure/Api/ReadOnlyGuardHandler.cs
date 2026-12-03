namespace ClippyJobs.McpServer.Infrastructure.Api;

/// <summary>The MCP server is read-only by construction: whatever code builds a request, only <c>GET</c> reaches the API (arc42 5.7).</summary>
public sealed class ReadOnlyGuardHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        request.Method == HttpMethod.Get
            ? base.SendAsync(request, cancellationToken)
            : throw new InvalidOperationException($"The MCP server is read-only, {request.Method} requests to the API are not allowed.");
}
