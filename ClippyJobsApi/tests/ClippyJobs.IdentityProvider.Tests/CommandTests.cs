using System.Security.Cryptography;
using ClippyJobs.IdentityProvider.Api;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class CommandTests
{
    [Fact]
    public void Generate_key_command_prints_a_single_line_key_that_can_be_loaded()
    {
        var output = Run(["generate-key"]).Trim();

        Assert.DoesNotContain('\n', output);
        var credentials = OpenIddictSetup.LoadSigningCredentials(output);
        Assert.IsType<Microsoft.IdentityModel.Tokens.RsaSecurityKey>(credentials.Key);
    }

    [Fact]
    public void Generate_key_command_prints_exactly_one_line()
    {
        var output = Run(["generate-key"]);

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
