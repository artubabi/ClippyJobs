using ClippyJobs.IdentityProvider.Application;
using ClippyJobs.IdentityProvider.Application.Tools;
using ClippyJobs.IdentityProvider.Infrastructure;

namespace ClippyJobs.IdentityProvider.Api;

public static class IdpCommands
{
    public static bool TryRun(string[] args)
    {
        switch (args)
        {
            case ["generate-key"]:
                Console.WriteLine(Run<SigningKeyService, string>(service => service.GenerateConfigurationValue()));
                return true;
            default:
                return false;
        }
    }

    private static TResult Run<TService, TResult>(Func<TService, TResult> command)
        where TService : notnull
    {
        using var services = new ServiceCollection()
            .AddIdentityProviderTools()
            .AddIdentityProviderApplication()
            .BuildServiceProvider();
        return command(services.GetRequiredService<TService>());
    }
}
