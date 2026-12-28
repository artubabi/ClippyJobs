using ClippyJobs.IdentityProvider.Domain.Clients;
using ClippyJobs.IdentityProvider.Domain.Users;

namespace ClippyJobs.IdentityProvider.Application.Tests;

internal sealed class FakeUserDirectory : IUserDirectory
{
    public Dictionary<(string Login, string Password), AuthenticatedUser> Users { get; } = [];

    public Task<AuthenticatedUser?> AuthenticateAsync(string login, string password, CancellationToken cancellationToken) =>
        Task.FromResult(Users.GetValueOrDefault((login, password)));
}

internal sealed class FakeClientDirectory : IClientDirectory
{
    public Dictionary<string, Client> Clients { get; } = [];

    public Task<IReadOnlyCollection<string>> GetRolesAsync(string clientId, CancellationToken cancellationToken) =>
        Task.FromResult(Clients.TryGetValue(clientId, out var client) ? client.Roles : []);

    public Task<IReadOnlyCollection<ExchangeRule>> GetExchangeRulesAsync(string clientId, CancellationToken cancellationToken) =>
        Task.FromResult(Clients.TryGetValue(clientId, out var client) ? client.Exchange : []);

    public Task UpsertAsync(Client client, CancellationToken cancellationToken)
    {
        Clients[client.ClientId] = client;
        return Task.CompletedTask;
    }
}
