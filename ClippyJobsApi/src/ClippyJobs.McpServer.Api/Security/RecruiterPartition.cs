using Microsoft.AspNetCore.Http;

namespace ClippyJobs.McpServer.Api.Security;

/// <summary>
/// The rate-limit partition of a request: the verified <c>sub</c> of the recruiter's token. <see cref="McpRequestGuard"/> validates the token
/// before the rate limiter runs, so a caller cannot choose its bucket; a request without a validated user is <c>unidentified</c>.
/// </summary>
public static class RecruiterPartition
{
    public const string Unidentified = "unidentified";

    public static string KeyFor(HttpContext context)
    {
        var subject = context.User.FindFirst(McpAuthenticationSetup.SubjectClaimType)?.Value;
        return context.User.Identity?.IsAuthenticated == true && !string.IsNullOrEmpty(subject) ? $"sub:{subject}" : Unidentified;
    }
}
