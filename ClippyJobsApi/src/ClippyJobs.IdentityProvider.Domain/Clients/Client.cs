using System.Text;

namespace ClippyJobs.IdentityProvider.Domain.Clients;

public sealed record Client(string ClientId, string ClientSecret, IReadOnlyCollection<string> Roles)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("ClientId = ").Append(ClientId);
        return true;
    }
}
