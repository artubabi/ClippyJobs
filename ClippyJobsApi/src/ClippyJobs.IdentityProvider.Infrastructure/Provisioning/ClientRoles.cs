using System.Text.Json;
using OpenIddict.Abstractions;

namespace ClippyJobs.IdentityProvider.Infrastructure.Provisioning;

public class ClientRoles(IOpenIddictApplicationManager applicationManager)
{
    public const string PropertyName = "roles";

    public async Task<IReadOnlyCollection<string>> GetAsync(string clientId, CancellationToken cancellationToken)
    {
        var application = await applicationManager.FindByClientIdAsync(clientId, cancellationToken);
        if (application is null)
        {
            return [];
        }

        var properties = await applicationManager.GetPropertiesAsync(application, cancellationToken);
        return properties.TryGetValue(PropertyName, out var roles)
            ? [.. roles.EnumerateArray().Select(role => role.GetString()!)]
            : [];
    }

    public static JsonElement ToProperty(IEnumerable<string> roles) => JsonSerializer.SerializeToElement(roles);
}
