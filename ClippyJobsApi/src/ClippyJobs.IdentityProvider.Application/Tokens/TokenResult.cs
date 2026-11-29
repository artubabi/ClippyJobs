using System.Security.Claims;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public abstract record TokenResult
{
    private TokenResult()
    {
    }

    public sealed record Granted(ClaimsPrincipal Principal) : TokenResult;

    public sealed record InvalidGrant : TokenResult;
}
