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
    IReadOnlyCollection<string>? Scopes = null,
    string? Resource = null)
{
    /// <param name="resource">The <c>resource</c> parameter: the token is for this resource if it is configured (null: the default audience).</param>
    public static TokenRequest ForPassword(string username, string password, string? resource = null) =>
        new(TokenGrantType.Password, username, password, null, Resource: resource);

    public static TokenRequest ForClientCredentials(string clientId) =>
        new(TokenGrantType.ClientCredentials, null, null, clientId);

    public static TokenRequest ForTokenExchange(string clientId, SubjectToken subject, string? audience, IReadOnlyCollection<string> scopes) =>
        new(TokenGrantType.TokenExchange, null, null, clientId, subject, audience, scopes);

    // The generated ToString would print the cleartext password into any log line or message that formats the request
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(CultureInfo.InvariantCulture, $"GrantType = {GrantType}, Username = {Username}, ClientId = {ClientId}, Resource = {Resource}");
        return true;
    }
}
