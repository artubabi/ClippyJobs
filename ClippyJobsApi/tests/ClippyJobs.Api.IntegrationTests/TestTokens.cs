using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClippyJobs.Api.IntegrationTests;

public static class TestTokens
{
    public const string Issuer = "https://test-idp.local/";
    public const string Audience = "clippyjobs-api";

    public static RsaSecurityKey SigningKey { get; } = new(RSA.Create(2048)) { KeyId = "test-key" };

    /// <summary>A token with <paramref name="actor"/> is a delegated one: it carries <c>act: {"sub": actor}</c> like the IdP writes it after a token exchange.</summary>
    public static string Create(IReadOnlyList<string> roles, string subject = "test-subject", string? actor = null, TimeSpan? lifetime = null)
    {
        var claims = roles.Select(role => new Claim("role", role)).Append(new Claim("sub", subject));
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity(claims),
            Claims = actor is null ? null : new Dictionary<string, object> { ["act"] = new Dictionary<string, object> { ["sub"] = actor } },
            NotBefore = now.AddMinutes(-60),
            IssuedAt = now.AddMinutes(-60),
            Expires = now.Add(lifetime ?? TimeSpan.FromMinutes(5)),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }
}
