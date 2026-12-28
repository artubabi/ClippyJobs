using System.Text;

namespace ClippyJobs.IdentityProvider.Domain.Clients;

/// <summary>
/// An application that gets tokens. A confidential client has a secret and gets tokens of its own or by token exchange. A public client runs in
/// the browser, cannot keep a secret and only signs users in; codes for it go to <see cref="RedirectUris"/> and nowhere else.
/// </summary>
public sealed record Client(string ClientId, string? ClientSecret, IReadOnlyCollection<string> Roles, IReadOnlyCollection<ExchangeRule> Exchange)
{
    public Client(string clientId, string clientSecret, IReadOnlyCollection<string> roles)
        : this(clientId, clientSecret, roles, [])
    {
    }

    public IReadOnlyCollection<Uri> RedirectUris { get; private init; } = [];

    public bool IsPublic => ClientSecret is null;

    public static Client Public(string clientId, IReadOnlyCollection<Uri> redirectUris) => new(clientId, null, [], []) { RedirectUris = redirectUris };

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("ClientId = ").Append(ClientId);
        return true;
    }
}
