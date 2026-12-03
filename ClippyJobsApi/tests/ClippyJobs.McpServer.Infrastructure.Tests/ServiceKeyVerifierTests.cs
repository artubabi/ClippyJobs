using System.Security.Cryptography;
using System.Text;
using ClippyJobs.McpServer.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Infrastructure.Tests;

public class ServiceKeyVerifierTests
{
    [Fact]
    public void The_service_key_matches_only_the_exact_key()
    {
        var exact = new string('a', 32);
        var key = new ServiceKeyVerifier(Options.Create(new ServiceKeySettings { ServiceApiKey = exact }));

        Assert.True(key.Matches(exact));
        Assert.False(key.Matches(exact[..31] + "A"));
        Assert.False(key.Matches(exact[..31]));
        Assert.False(key.Matches(exact + "a"));
        Assert.False(key.Matches(string.Empty));
        Assert.False(key.Matches(null));
    }

    [Fact]
    public void The_service_key_is_compared_in_constant_time_on_hashes_of_equal_length()
    {
        var source = File.ReadAllText(SourcePath("ServiceKeyVerifier.cs"));

        Assert.Contains("CryptographicOperations.FixedTimeEquals", source, StringComparison.Ordinal);
        Assert.Contains("SHA256.HashData", source, StringComparison.Ordinal);
        Assert.DoesNotContain("==", source.Replace("=>", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain(".Equals(", source, StringComparison.Ordinal);
        Assert.Equal(SHA256.HashSizeInBytes, SHA256.HashData(Encoding.UTF8.GetBytes("short")).Length);
    }

    private static string SourcePath(string file)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "ClippyJobs.McpServer.Infrastructure", "Security", file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(file);
    }
}
