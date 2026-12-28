namespace ClippyJobs.IdentityProvider.Application.Tokens;

public sealed record TokenRequest(
    TokenGrantType GrantType,
    string? ClientId,
    SubjectToken? Subject = null,
    string? Audience = null,
    IReadOnlyCollection<string>? Scopes = null)
{
    public static TokenRequest ForClientCredentials(string clientId) => new(TokenGrantType.ClientCredentials, clientId);

    public static TokenRequest ForTokenExchange(string clientId, SubjectToken subject, string? audience, IReadOnlyCollection<string> scopes) =>
        new(TokenGrantType.TokenExchange, clientId, subject, audience, scopes);
}
