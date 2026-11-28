using ClippyJobs.Common.Abstractions;
using ClippyJobs.IdentityProvider.Domain.Clients;
using ClippyJobs.IdentityProvider.Domain.Users;

namespace ClippyJobs.IdentityProvider.Application.Provisioning;

public class IdentityProvisioningService(IUserRepository users, IUnitOfWork unitOfWork, IClientDirectory clients)
{
    public async Task ProvisionAsync(ProvisioningPlan plan, CancellationToken cancellationToken)
    {
        foreach (var userPlan in plan.Users)
        {
            await UpsertUserAsync(userPlan, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        foreach (var client in plan.Clients)
        {
            await clients.UpsertAsync(client, cancellationToken);
        }
    }

    private async Task UpsertUserAsync(UserProvisioning userPlan, CancellationToken cancellationToken)
    {
        var user = await users.GetByLoginAsync(userPlan.Login, cancellationToken);
        if (user is null)
        {
            await users.AddAsync(new User(userPlan.Login, userPlan.PasswordHash, userPlan.Roles), cancellationToken);
            return;
        }

        user.ChangePasswordHash(userPlan.PasswordHash);
        user.ReplaceRoles(userPlan.Roles);
    }
}
