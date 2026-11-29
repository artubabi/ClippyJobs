namespace ClippyJobs.IdentityProvider.Application.Tokens;

public sealed record TokenRequest(TokenGrantType GrantType, string? Username, string? Password, string? ClientId)
{
    public static TokenRequest ForPassword(string username, string password) =>
        new(TokenGrantType.Password, username, password, null);

    public static TokenRequest ForClientCredentials(string clientId) =>
        new(TokenGrantType.ClientCredentials, null, null, clientId);
}
