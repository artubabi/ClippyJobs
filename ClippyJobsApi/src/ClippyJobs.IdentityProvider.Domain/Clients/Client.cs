using System.Text;

namespace ClippyJobs.IdentityProvider.Domain.Clients;

public sealed record Client(string ClientId, string ClientSecret, IReadOnlyCollection<string> Roles, IReadOnlyCollection<ExchangeRule> Exchange)
{
    public Client(string clientId, string clientSecret, IReadOnlyCollection<string> roles)
        : this(clientId, clientSecret, roles, [])
    {
    }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("ClientId = ").Append(ClientId);
        return true;
    }
}
