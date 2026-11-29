using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ClippyJobs.McpServer.Security;

/// <summary>
/// The rate-limit partition of a request: the <c>sub</c> of the bearer token, read without validating the token. It is used for bucketing only;
/// a forged <c>sub</c> gains nothing, because the API rejects a token it cannot validate.
/// </summary>
public static class RecruiterPartition
{
    public const string Unidentified = "unidentified";

    private static readonly JsonWebTokenHandler Handler = new();

    public static string KeyFor(HttpContext context) => KeyFor(McpRequestGuard.BearerToken(context.Request));

    public static string KeyFor(string? token)
    {
        if (token is null || !Handler.CanReadToken(token))
        {
            return Unidentified;
        }

        try
        {
            var subject = Handler.ReadJsonWebToken(token).Subject;
            return string.IsNullOrEmpty(subject) ? Unidentified : $"sub:{subject}";
        }
        catch (ArgumentException)
        {
            return Unidentified;
        }
    }
}
