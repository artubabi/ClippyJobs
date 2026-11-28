using ClippyJobs.IdentityProvider.Application.Provisioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

public class ProvisioningHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<IdpOptions> options,
    ILogger<ProvisioningHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var plan = options.Value.ToPlan();

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityProvisioningService>().ProvisionAsync(plan, cancellationToken);

        logger.LogInformation("Provisioned {UserCount} users and {ClientCount} clients", plan.Users.Count, plan.Clients.Count);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
