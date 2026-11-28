using System.Text;
using ClippyJobs.IdentityProvider.Domain.Clients;

namespace ClippyJobs.IdentityProvider.Application.Provisioning;

public sealed record ProvisioningPlan(IReadOnlyCollection<UserProvisioning> Users, IReadOnlyCollection<Client> Clients);

public sealed record UserProvisioning(string Login, string PasswordHash, IReadOnlyCollection<string> Roles)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Login = ").Append(Login);
        return true;
    }
}
