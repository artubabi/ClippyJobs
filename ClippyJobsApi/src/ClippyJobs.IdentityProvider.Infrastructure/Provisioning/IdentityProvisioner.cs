using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

public class IdentityProvisioner(
    IdpDbContext dbContext,
    IOpenIddictApplicationManager applicationManager,
    IOptions<IdpOptions> options,
    ILogger<IdentityProvisioner> logger)
{
    public async Task ProvisionAsync(CancellationToken cancellationToken)
    {
        foreach (var userOptions in options.Value.Users)
        {
            await UpsertUserAsync(userOptions, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var clientOptions in options.Value.Clients)
        {
            await UpsertClientAsync(clientOptions, cancellationToken);
        }

        logger.LogInformation(
            "Provisioned {UserCount} users and {ClientCount} clients",
            options.Value.Users.Count,
            options.Value.Clients.Count);
    }

    private async Task UpsertUserAsync(IdpUserOptions userOptions, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Login == userOptions.Login, cancellationToken);
        if (user is null)
        {
            dbContext.Users.Add(new IdpUser(userOptions.Login, userOptions.PasswordHash, userOptions.Roles));
            return;
        }

        user.ChangePasswordHash(userOptions.PasswordHash);
        user.ReplaceRoles(userOptions.Roles);
    }

    private async Task UpsertClientAsync(IdpClientOptions clientOptions, CancellationToken cancellationToken)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientOptions.ClientId,
            ClientSecret = clientOptions.ClientSecret,
            ClientType = ClientTypes.Confidential,
            Permissions = { Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials },
        };
        descriptor.Properties[ClientRoles.PropertyName] = ClientRoles.ToProperty(clientOptions.Roles);

        var existing = await applicationManager.FindByClientIdAsync(clientOptions.ClientId, cancellationToken);
        if (existing is null)
        {
            await applicationManager.CreateAsync(descriptor, cancellationToken);
        }
        else
        {
            await applicationManager.UpdateAsync(existing, descriptor, cancellationToken);
        }
    }
}
