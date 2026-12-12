using System.Globalization;
using System.Text;

namespace ClippyJobs.IdentityProvider.Application.Tokens;

public sealed record TokenRequest(
    TokenGrantType GrantType,
    string? Username,
    string? Password,
    string? ClientId,
    SubjectToken? Subject = null,
    string? Audience = null,
    IReadOnlyCollection<string>? Scopes = null)
{
    public static TokenRequest ForPassword(string username, string password) =>
        new(TokenGrantType.Password, username, password, null);

    public static TokenRequest ForClientCredentials(string clientId) =>
        new(TokenGrantType.ClientCredentials, null, null, clientId);

    public static TokenRequest ForTokenExchange(string clientId, SubjectToken subject, string? audience, IReadOnlyCollection<string> scopes) =>
        new(TokenGrantType.TokenExchange, null, null, clientId, subject, audience, scopes);

    // The generated ToString would print the cleartext password into any log line or message that formats the request
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(CultureInfo.InvariantCulture, $"GrantType = {GrantType}, Username = {Username}, ClientId = {ClientId}");
        return true;
    }
}
