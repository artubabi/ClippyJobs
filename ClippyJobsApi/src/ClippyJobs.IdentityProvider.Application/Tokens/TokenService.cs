using ClippyJobs.IdentityProvider.Application.Authentication;
using ClippyJobs.IdentityProvider.Application.Clients;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public class TokenService(
    UserAuthenticationService authentication,
    ClientTokenService clients,
    TokenExchangeService exchange,
    TokenGrantFactory grantFactory,
    ITokenPrincipalFactory principalFactory)
{
    public Task<TokenResult> IssueAsync(TokenRequest request, CancellationToken cancellationToken) => request.GrantType switch
    {
        TokenGrantType.Password => IssueForUserAsync(request.Username!, request.Password!, request.Resource, cancellationToken),
        TokenGrantType.ClientCredentials => IssueForClientAsync(request.ClientId!, cancellationToken),
        TokenGrantType.TokenExchange => ExchangeAsync(request, cancellationToken),
        _ => throw new InvalidOperationException("The specified grant type is not supported."),
    };

    private async Task<TokenResult> IssueForUserAsync(string login, string password, string? resource, CancellationToken cancellationToken)
    {
        var user = await authentication.AuthenticateAsync(login, password, cancellationToken);
        if (user is null)
        {
            return new TokenResult.InvalidGrant();
        }

        if (resource is null)
        {
            return Grant(grantFactory.ForUser(user));
        }

        // OpenIddict already refuses an unregistered resource; this keeps the rule in our code too, after the credentials check
        return grantFactory.FindResource(resource) is { } known
            ? Grant(TokenGrantFactory.ForUserAndResource(user, known))
            : new TokenResult.InvalidGrant();
    }

    private async Task<TokenResult> IssueForClientAsync(string clientId, CancellationToken cancellationToken)
    {
        var roles = await clients.GetRolesAsync(clientId, cancellationToken);
        return Grant(grantFactory.ForClient(clientId, roles));
    }

    private async Task<TokenResult> ExchangeAsync(TokenRequest request, CancellationToken cancellationToken)
    {
        // An anonymous request has no client, and so no rules
        if (string.IsNullOrEmpty(request.ClientId))
        {
            return new TokenResult.InvalidGrant();
        }

        var grant = await exchange.ExchangeAsync(request.ClientId, request.Subject!, request.Audience, request.Scopes ?? [], cancellationToken);
        return grant is null ? new TokenResult.InvalidGrant() : Grant(grant);
    }

    private TokenResult.Granted Grant(TokenGrant grant) => new(principalFactory.Create(grant));
}
