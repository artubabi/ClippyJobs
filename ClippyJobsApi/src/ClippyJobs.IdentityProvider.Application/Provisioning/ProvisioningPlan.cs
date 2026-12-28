using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Provisioning;

public sealed record ProvisioningPlan(IReadOnlyCollection<Client> Clients);
