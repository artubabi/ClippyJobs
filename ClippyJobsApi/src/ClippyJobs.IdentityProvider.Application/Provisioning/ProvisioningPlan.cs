using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Provisioning;

public sealed record ProvisioningPlan(IReadOnlyCollection<UserProvisioning> Users, IReadOnlyCollection<Client> Clients);

public sealed record UserProvisioning(string Login, string PasswordHash, IReadOnlyCollection<string> Roles);
