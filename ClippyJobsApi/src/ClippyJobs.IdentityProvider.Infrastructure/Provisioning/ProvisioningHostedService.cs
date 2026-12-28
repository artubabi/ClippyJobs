using ClippyJobs.IdentityProvider.Application.Provisioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

public class ProvisioningHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<IdpOptions> options,
    TimeProvider timeProvider,
    ILogger<ProvisioningHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var plan = options.Value.ToPlan();

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityProvisioningService>().ProvisionAsync(plan, cancellationToken);

        // Used and expired authorization codes; a few rows per sign-in need no scheduler
        var codes = await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().PruneAsync(timeProvider.GetUtcNow(), cancellationToken);

        logger.LogInformation("Provisioned {ClientCount} clients and deleted {CodeCount} old codes", plan.Clients.Count, codes);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
