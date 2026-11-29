using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.IdentityProvider.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class ClaimsAndCliTests
{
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

    [Theory]
    [InlineData("hash")]
    [InlineData("generate-key")]
    public void Each_command_prints_exactly_one_line(string command)
    {
        string[] args = command == "hash" ? ["hash", "S3cret!"] : [command];

        var output = Run(args);

        Assert.Matches(@"^[^\r\n]+\r?\n$", output);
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
