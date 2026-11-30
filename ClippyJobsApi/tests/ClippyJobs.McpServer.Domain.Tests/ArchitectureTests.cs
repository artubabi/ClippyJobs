using System.Xml.Linq;

namespace ClippyJobs.McpServer.Domain.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Domain_project_has_no_package_and_references_only_the_common_abstractions()
    {
        var references = References("ClippyJobs.McpServer.Domain", ["PackageReference", "ProjectReference", "FrameworkReference"]);

        Assert.Equal(["..\\ClippyJobs.Common.Abstractions\\ClippyJobs.Common.Abstractions.csproj"], references);
    }

    [Theory]
    [InlineData("ClippyJobs.McpServer.Domain")]
    [InlineData("ClippyJobs.McpServer.Application")]
    [InlineData("ClippyJobs.McpServer.Infrastructure")]
    [InlineData("ClippyJobs.McpServer.Api")]
    public void No_mcp_server_project_references_core_or_the_identity_provider(string project)
    {
        var references = References(project, ["ProjectReference"]);

        Assert.DoesNotContain(references, r => r.Contains("ClippyJobs.Core.", StringComparison.Ordinal) || r.Contains("ClippyJobs.IdentityProvider.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ClippyJobs.McpServer.Domain")]
    [InlineData("ClippyJobs.McpServer.Application")]
    [InlineData("ClippyJobs.McpServer.Infrastructure")]
    public void Only_the_host_references_the_mcp_sdk(string project)
    {
        var references = References(project, ["PackageReference"]);

        Assert.DoesNotContain(references, r => r.StartsWith("ModelContextProtocol", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("System.Text.Json")]
    [InlineData("System.Security.Cryptography")]
    [InlineData("System.Net.Http")]
    [InlineData("System.IO")]
    public void Domain_sources_use_no_technical_namespace(string technical)
    {
        var sources = Directory.EnumerateFiles(Path.Combine(FindApiRoot(), "src", "ClippyJobs.McpServer.Domain"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        Assert.DoesNotContain(sources, file => File.ReadAllText(file).Contains($"using {technical}", StringComparison.Ordinal));
    }

    private static List<string> References(string project, IReadOnlyList<string> kinds)
    {
        var csproj = Path.Combine(FindApiRoot(), "src", project, $"{project}.csproj");

        return [.. XDocument.Load(csproj)
            .Descendants()
            .Where(e => kinds.Contains(e.Name.LocalName))
            .Select(e => (string?)e.Attribute("Include") ?? string.Empty)];
    }

    private static string FindApiRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ClippyJobsApi.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ClippyJobsApi.slnx not found.");
    }
}
