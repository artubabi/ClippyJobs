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
        var key = new ServiceKeyVerifier(Options.Create(new ServiceKeySettings { ServiceApiKey = "0123456789abcdef0123456789abcdef" }));

        Assert.True(key.Matches("0123456789abcdef0123456789abcdef"));
        Assert.False(key.Matches("0123456789abcdef0123456789abcdeF"));
        Assert.False(key.Matches("0123456789abcdef0123456789abcde"));
        Assert.False(key.Matches("0123456789abcdef0123456789abcdef0"));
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
