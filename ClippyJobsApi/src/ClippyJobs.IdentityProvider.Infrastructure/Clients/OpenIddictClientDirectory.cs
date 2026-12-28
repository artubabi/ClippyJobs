using System.Text.Json;
using ClippyJobs.IdentityProvider.Domain.Clients;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Infrastructure.Clients;

public class OpenIddictClientDirectory(IOpenIddictApplicationManager applicationManager) : IClientDirectory
{
    public const string PropertyName = "roles";
    public const string ExchangePropertyName = "exchange";

    public async Task<IReadOnlyCollection<string>> GetRolesAsync(string clientId, CancellationToken cancellationToken)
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

    public async Task<IReadOnlyCollection<ExchangeRule>> GetExchangeRulesAsync(string clientId, CancellationToken cancellationToken)
    {
        var application = await applicationManager.FindByClientIdAsync(clientId, cancellationToken);
        if (application is null)
        {
            return [];
        }

        var properties = await applicationManager.GetPropertiesAsync(application, cancellationToken);
        return properties.TryGetValue(ExchangePropertyName, out var rules)
            ? [.. rules.Deserialize<List<StoredRule>>()!.Select(rule => new ExchangeRule(rule.SubjectAudience, rule.Audience, rule.Scopes, TimeSpan.FromSeconds(rule.LifetimeSeconds), rule.SubjectActor))]
            : [];
    }

    public async Task UpsertAsync(Client client, CancellationToken cancellationToken)
    {
        var descriptor = client.IsPublic ? DescribePublic(client) : DescribeConfidential(client);
        var existing = await applicationManager.FindByClientIdAsync(client.ClientId, cancellationToken);
        if (existing is null)
        {
            await applicationManager.CreateAsync(descriptor, cancellationToken);
        }
        else
        {
            await applicationManager.UpdateAsync(existing, descriptor, cancellationToken);
        }
    }

    private static OpenIddictApplicationDescriptor DescribePublic(Client client)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = client.ClientId,
            ClientType = ClientTypes.Public,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.ResponseTypes.Code,
            },
        };
        descriptor.RedirectUris.UnionWith(client.RedirectUris);
        return descriptor;
    }

    private static OpenIddictApplicationDescriptor DescribeConfidential(Client client)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = client.ClientId,
            ClientSecret = client.ClientSecret,
            ClientType = ClientTypes.Confidential,
            Permissions = { Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials },
        };
        descriptor.Properties[PropertyName] = JsonSerializer.SerializeToElement(client.Roles);
        if (client.Exchange.Count > 0)
        {
            descriptor.Permissions.Add(Permissions.GrantTypes.TokenExchange);
            foreach (var rule in client.Exchange)
            {
                descriptor.Permissions.Add(Permissions.Prefixes.Audience + rule.Audience);
                foreach (var scope in rule.Scopes)
                {
                    descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
                }
            }

            descriptor.Properties[ExchangePropertyName] = JsonSerializer.SerializeToElement(
                client.Exchange.Select(rule => new StoredRule(rule.SubjectAudience, rule.Audience, [.. rule.Scopes], (int)rule.Lifetime.TotalSeconds, rule.SubjectActor)).ToList());
        }

        return descriptor;
    }

    private sealed record StoredRule(string SubjectAudience, string Audience, List<string> Scopes, int LifetimeSeconds, string? SubjectActor);
}
