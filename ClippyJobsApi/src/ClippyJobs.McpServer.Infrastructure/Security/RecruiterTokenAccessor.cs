using ClippyJobs.McpServer.Domain.Security;
using Microsoft.AspNetCore.Http;

namespace ClippyJobs.McpServer.Infrastructure.Security;

/// <summary>
/// The recruiter's bearer token of the current MCP request, kept in <see cref="HttpContext.Items"/> so it lives exactly as long as the request.
/// It is exchanged for a token of the API (<see cref="IApiTokenExchange"/>), never sent to the API, never logged, never part of a tool result and never returned (arc42 8.3).
/// </summary>
public sealed class RecruiterTokenAccessor(IHttpContextAccessor httpContextAccessor) : IRecruiterTokenSource
{
    private const string ItemKey = "ClippyJobs.McpServer.RecruiterToken";

    public string Token =>
        httpContextAccessor.HttpContext?.Items[ItemKey] as string
        ?? throw new InvalidOperationException("The current request carries no recruiter token.");

    public static void Store(HttpContext context, string token) => context.Items[ItemKey] = token;
}
