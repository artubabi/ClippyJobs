using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Provisioning;

public class IdentityProvisioningService(IClientDirectory clients)
{
    public async Task ProvisionAsync(ProvisioningPlan plan, CancellationToken cancellationToken)
    {
        foreach (var client in plan.Clients)
        {
            await clients.UpsertAsync(client, cancellationToken);
        }
    }
}
