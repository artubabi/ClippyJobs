namespace ClippyJobs.IdentityProvider.Domain.Clients;

public interface IClientDirectory
{
    Task<IReadOnlyCollection<string>> GetRolesAsync(string clientId, CancellationToken cancellationToken);

    Task UpsertAsync(Client client, CancellationToken cancellationToken);
}
