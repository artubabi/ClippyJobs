using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ClippyJobs.McpServer.Tests;

/// <summary>Unsigned JWT-shaped tokens, built at run time so that no token literal sits in the sources. The MCP server reads only their <c>sub</c>.</summary>
public static class TestTokens
{
    public static string WithoutSignature(string subject, string signature = "") =>
        $"{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes("""{"alg":"none"}"""))}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes($$"""{"sub":"{{subject}}"}"""))}.{signature}";
}
