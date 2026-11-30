using ClippyJobs.McpServer.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Api.Security;

/// <summary>
/// In front of the MCP endpoint: a request needs the service key (<c>X-Service-Key</c>) and a bearer token, otherwise it is <c>401</c>.
/// The token is not validated here. The API validates it on every call and decides what the recruiter may see (arc42 8.3).
/// </summary>
public sealed class McpRequestGuard(RequestDelegate next, IOptions<McpServerSettings> settings)
{
    public const string ServiceKeyHeader = "X-Service-Key";

    private const string BearerPrefix = "Bearer ";

    private readonly ServiceKey _serviceKey = new(settings.Value.ServiceApiKey);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(McpEndpoint.Path, StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var token = BearerToken(context.Request);
        if (!_serviceKey.Matches(context.Request.Headers[ServiceKeyHeader].ToString()) || token is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        RecruiterTokenAccessor.Store(context, token);
        await next(context);
    }

    public static string? BearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = header[BearerPrefix.Length..].Trim();
        return token.Length > 0 ? token : null;
    }
}
