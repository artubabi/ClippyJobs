using System.Security.Cryptography;
using System.Text;
using ClippyJobs.McpServer.Domain.Security;
using Microsoft.Extensions.Options;

namespace ClippyJobs.McpServer.Infrastructure.Security;

/// <summary>The shared service key of the MCP clients. The comparison takes the same time for every candidate of the same length and hashes both sides first, so neither content nor length leaks through timing.</summary>
public sealed class ServiceKeyVerifier(IOptions<ServiceKeySettings> settings) : IServiceKeyVerifier
{
    private readonly byte[] _expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(settings.Value.ServiceApiKey));

    public bool Matches(string? candidate) =>
        !string.IsNullOrEmpty(candidate)
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(candidate)), _expectedHash);
}
