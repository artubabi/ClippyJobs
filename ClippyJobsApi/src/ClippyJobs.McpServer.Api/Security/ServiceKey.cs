using System.Security.Cryptography;
using System.Text;

namespace ClippyJobs.McpServer.Security;

/// <summary>The shared service key of the MCP clients. The comparison takes the same time for every candidate of the same length and hashes both sides first, so neither content nor length leaks through timing.</summary>
public sealed class ServiceKey(string expected)
{
    private readonly byte[] _expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));

    public bool Matches(string? candidate) =>
        !string.IsNullOrEmpty(candidate)
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(candidate)), _expectedHash);
}
