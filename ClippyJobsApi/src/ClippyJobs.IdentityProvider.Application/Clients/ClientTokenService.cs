using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Clients;

public class ClientTokenService(IClientDirectory clients)
{
    public Task<IReadOnlyCollection<string>> GetRolesAsync(string clientId, CancellationToken cancellationToken) =>
        clients.GetRolesAsync(clientId, cancellationToken);

    public Task<IReadOnlyCollection<ExchangeRule>> GetExchangeRulesAsync(string clientId, CancellationToken cancellationToken) =>
        clients.GetExchangeRulesAsync(clientId, cancellationToken);
}
