namespace ClippyJobs.IdentityProvider.Application.Tokens;

/// <summary>The grants whose token this application decides. An authorization code already carries the decision (see <c>UserSessionService</c>).</summary>
public enum TokenGrantType
{
    ClientCredentials,
    TokenExchange,
}
