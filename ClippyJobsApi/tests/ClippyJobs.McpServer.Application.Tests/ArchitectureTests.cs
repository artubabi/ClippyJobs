using System.Xml.Linq;

namespace ClippyJobs.McpServer.Application.Tests;

public class ArchitectureTests
{
    private static readonly string[] LowerLayers = ["ClippyJobs.McpServer.Domain", "ClippyJobs.McpServer.Application"];

    [Fact]
    public void Application_project_references_only_its_domain()
    {
        var references = References(["ProjectReference"]);

        Assert.Equal(["..\\ClippyJobs.McpServer.Domain\\ClippyJobs.McpServer.Domain.csproj"], references);
    }

    [Fact]
    public void Application_project_references_only_the_options_abstractions_as_package()
    {
        var packages = References(["PackageReference", "FrameworkReference"]).Order(StringComparer.Ordinal);

        Assert.Equal(["Microsoft.Extensions.Options"], packages);
    }

    [Fact]
    public void Only_infrastructure_registers_services()
    {
        var sources = LowerLayers
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(FindApiRoot(), "src", project), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        Assert.DoesNotContain(sources, file => File.ReadAllText(file).Contains("IServiceCollection", StringComparison.Ordinal));
    }

    private static List<string> References(IReadOnlyList<string> kinds)
    {
        var csproj = Path.Combine(FindApiRoot(), "src", "ClippyJobs.McpServer.Application", "ClippyJobs.McpServer.Application.csproj");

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
