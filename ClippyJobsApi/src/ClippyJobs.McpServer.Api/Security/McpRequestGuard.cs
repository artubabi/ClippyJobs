using ClippyJobs.McpServer.Domain.Security;
using ClippyJobs.McpServer.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace ClippyJobs.McpServer.Api.Security;

/// <summary>
/// In front of the MCP endpoint: a request needs the service key (<c>X-Service-Key</c>) and a valid recruiter token (issuer, signature, lifetime,
/// audience, <c>Recruiter</c> role), otherwise it is <c>401</c> before any rate-limit slot or API call is used. The token is still forwarded
/// to the API, which validates it again and decides what the recruiter may see (arc42 8.3).
/// </summary>
public sealed class McpRequestGuard(RequestDelegate next, IServiceKeyVerifier serviceKey)
{
    public const string ServiceKeyHeader = "X-Service-Key";

    private const string BearerPrefix = "Bearer ";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(McpEndpoint.Path, StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var token = BearerToken(context.Request);
        if (!serviceKey.Matches(context.Request.Headers[ServiceKeyHeader].ToString()) || token is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var result = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
        if (!result.Succeeded || !result.Principal.IsInRole(McpAuthenticationSetup.RecruiterRole))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        context.User = result.Principal;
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
