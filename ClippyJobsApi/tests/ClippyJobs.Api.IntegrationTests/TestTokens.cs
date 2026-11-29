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

    public static string Create(IReadOnlyList<string> roles, string subject = "test-subject")
    {
        var claims = roles.Select(role => new Claim("role", role)).Append(new Claim("sub", subject));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }
}
