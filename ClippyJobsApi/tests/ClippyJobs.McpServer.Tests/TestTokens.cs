using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClippyJobs.McpServer.Tests;

/// <summary>Tokens built at run time, so that no token literal sits in the sources. <see cref="Create"/> signs with the key of the test authority.</summary>
public static class TestTokens
{
    public const string Issuer = "https://test-idp.local/";
    public const string Audience = "clippyjobs-mcp";
    public const string Scope = "mcp:read";

    public static RsaSecurityKey SigningKey { get; } = new(RSA.Create(2048)) { KeyId = "test-key" };

    private static RsaSecurityKey ForeignKey { get; } = new(RSA.Create(2048)) { KeyId = "test-key" };

    public static string Create(
        string subject = "recruiter",
        IReadOnlyList<string>? roles = null,
        string issuer = Issuer,
        string audience = Audience,
        string? scope = Scope,
        TimeSpan? lifetime = null,
        bool foreignKey = false,
        bool withSubject = true,
        TimeSpan? notBeforeIn = null)
    {
        var claims = (roles ?? ["Recruiter"]).Select(role => new Claim("role", role)).ToList();
        if (withSubject)
        {
            claims.Add(new Claim("sub", subject));
        }

        if (scope is not null)
        {
            claims.Add(new Claim("scope", scope));
        }

        var now = DateTime.UtcNow;
        var life = lifetime ?? TimeSpan.FromMinutes(5);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = notBeforeIn is { } later ? now.Add(later) : life < TimeSpan.Zero ? now.AddMinutes(-60) : now.AddMinutes(-1),
            IssuedAt = life < TimeSpan.Zero ? now.AddMinutes(-60) : now.AddMinutes(-1),
            Expires = now.Add(life),
            SigningCredentials = new SigningCredentials(foreignKey ? ForeignKey : SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }

    /// <summary>A JWT-shaped token that claims <c>alg: none</c> and the given <c>sub</c>, with whatever signature part is passed.</summary>
    public static string WithoutSignature(string subject, string signature = "") =>
        $"{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes("""{"alg":"none"}"""))}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes($$"""{"sub":"{{subject}}","role":"Recruiter","iss":"{{Issuer}}","aud":"{{Audience}}","scope":"{{Scope}}"}"""))}.{signature}";
}
