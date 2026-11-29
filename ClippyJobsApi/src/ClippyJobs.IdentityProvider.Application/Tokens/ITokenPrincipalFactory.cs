using System.Security.Claims;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public interface ITokenPrincipalFactory
{
    ClaimsPrincipal Create(TokenGrant grant);
}
