using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.IdentityProvider.Application.Tokens;
using ClippyJobs.IdentityProvider.Domain.Users;
using ClippyJobs.IdentityProvider.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class ClaimsAndCliTests
{
    private static readonly TokenGrantFactory Factory = new(Options.Create(new IdpTokenOptions()));

    [Fact]
    public void User_principal_has_subject_roles_audience_lifetime_and_access_token_destinations()
    {
        var user = new User("alice", "hash", ["Operator", "Reviewer"]);

        var principal = TokenPrincipal.Create(Factory.ForUser(user));

        Assert.Equal(user.Id.ToString(), principal.GetClaim(Claims.Subject));
        Assert.Equal(["Operator", "Reviewer"], principal.GetClaims(Claims.Role).Order());
        Assert.Equal(["clippyjobs-api"], principal.GetAudiences().ToArray());
        Assert.Equal(TimeSpan.FromMinutes(60), principal.GetAccessTokenLifetime());
        Assert.All(principal.Claims, claim => Assert.Equal([Destinations.AccessToken], claim.GetDestinations().ToArray()));
    }

    [Fact]
    public void Client_principal_uses_the_client_id_as_subject_and_a_shorter_lifetime()
    {
        var principal = TokenPrincipal.Create(Factory.ForClient("svc", ["Writer"]));

        Assert.Equal("svc", principal.GetClaim(Claims.Subject));
        Assert.Equal(["Writer"], principal.GetClaims(Claims.Role).ToArray());
        Assert.Equal(TimeSpan.FromMinutes(15), principal.GetAccessTokenLifetime());
    }

    [Fact]
    public void Principal_without_roles_has_no_role_claims()
    {
        Assert.Empty(TokenPrincipal.Create(Factory.ForClient("svc", [])).GetClaims(Claims.Role));
    }

    [Fact]
    public void Lifetimes_and_audience_come_from_configuration()
    {
        var factory = new TokenGrantFactory(Options.Create(new IdpTokenOptions { Audience = "other", UserTokenLifetimeMinutes = 5, ClientTokenLifetimeMinutes = 2 }));

        Assert.Equal(["other"], TokenPrincipal.Create(factory.ForUser(new User("a", "h", []))).GetAudiences().ToArray());
        Assert.Equal(TimeSpan.FromMinutes(5), TokenPrincipal.Create(factory.ForUser(new User("a", "h", []))).GetAccessTokenLifetime());
        Assert.Equal(TimeSpan.FromMinutes(2), TokenPrincipal.Create(factory.ForClient("c", [])).GetAccessTokenLifetime());
    }

    [Fact]
    public void Replacing_roles_keeps_existing_ones_and_is_idempotent()
    {
        var user = new User("alice", "hash", ["A", "B"]);

        user.ReplaceRoles(["B", "C", "C"]);
        user.ReplaceRoles(["B", "C"]);

        Assert.Equal(["B", "C"], user.RoleNames.Order());
    }

    [Fact]
    public void Hash_command_prints_a_hash_that_verifies_the_password()
    {
        var output = Run(["hash", "S3cret!"]);

        var verification = new PasswordHasher<object>().VerifyHashedPassword(new object(), output.Trim(), "S3cret!");
        Assert.Equal(PasswordVerificationResult.Success, verification);
    }

    [Fact]
    public void Generate_key_command_prints_a_single_line_key_that_can_be_loaded()
    {
        var output = Run(["generate-key"]).Trim();

        Assert.DoesNotContain('\n', output);
        var credentials = OpenIddictSetup.LoadSigningCredentials(output);
        Assert.IsType<Microsoft.IdentityModel.Tokens.RsaSecurityKey>(credentials.Key);
    }

    [Fact]
    public void Unknown_command_is_not_handled()
    {
        Assert.False(IdpCommands.TryRun([]));
        Assert.False(IdpCommands.TryRun(["--urls", "http://x"]));
    }

    [Fact]
    public void Generated_key_is_an_rsa_2048_private_key()
    {
        var pem = Run(["generate-key"]).Trim().Replace("\\n", "\n", StringComparison.Ordinal);

        using var rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        Assert.Equal(2048, rsa.KeySize);
    }

    private static string Run(string[] args)
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            Assert.True(IdpCommands.TryRun(args));
        }
        finally
        {
            Console.SetOut(original);
        }

        return writer.ToString();
    }
}
