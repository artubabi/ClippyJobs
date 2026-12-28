using ClippyJobs.IdentityProvider.Application.Clients;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public class TokenService(
    ClientTokenService clients,
    TokenExchangeService exchange,
    TokenGrantFactory grantFactory,
    ITokenPrincipalFactory principalFactory)
{
    public Task<TokenResult> IssueAsync(TokenRequest request, CancellationToken cancellationToken) => request.GrantType switch
    {
        TokenGrantType.ClientCredentials => IssueForClientAsync(request.ClientId!, cancellationToken),
        TokenGrantType.TokenExchange => ExchangeAsync(request, cancellationToken),
        _ => throw new InvalidOperationException("The specified grant type is not supported."),
    };

    private async Task<TokenResult> IssueForClientAsync(string clientId, CancellationToken cancellationToken)
    {
        var roles = await clients.GetRolesAsync(clientId, cancellationToken);
        return Grant(grantFactory.ForClient(clientId, roles));
    }

    private async Task<TokenResult> ExchangeAsync(TokenRequest request, CancellationToken cancellationToken)
    {
        // OpenIddict requires a client; without one there are no rules
        if (string.IsNullOrEmpty(request.ClientId))
        {
            return new TokenResult.InvalidGrant();
        }

        var grant = await exchange.ExchangeAsync(request.ClientId, request.Subject!, request.Audience, request.Scopes ?? [], cancellationToken);
        return grant is null ? new TokenResult.InvalidGrant() : Grant(grant);
    }

    private TokenResult.Granted Grant(TokenGrant grant) => new(principalFactory.Create(grant));
}
