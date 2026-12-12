using ClippyJobs.Common.Abstractions;
using ClippyJobs.IdentityProvider.Domain.Clients;
using ClippyJobs.IdentityProvider.Domain.Users;

namespace ClippyJobs.IdentityProvider.Application.Tests;

internal sealed class CountingPasswordHasher : IPasswordHasher
{
    public int HashCalls { get; private set; }

    public int VerifyCalls { get; private set; }

    public string Hash(string password)
    {
        HashCalls++;
        return $"hash:{password}";
    }

    public bool Verify(string hash, string password)
    {
        VerifyCalls++;
        return hash == $"hash:{password}";
    }
}

internal sealed class FakeUserRepository : IUserRepository
{
    public List<User> Users { get; } = [];

    public Task<User?> GetByLoginAsync(string login, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(user => user.Login == login));

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(user => user.Id == id));

    public Task AddAsync(User aggregate, CancellationToken cancellationToken)
    {
        Users.Add(aggregate);
        return Task.CompletedTask;
    }

    public void Remove(User aggregate) => Users.Remove(aggregate);
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCalls { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCalls++;
        return Task.FromResult(0);
    }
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
