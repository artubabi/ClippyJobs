using System.Xml.Linq;

namespace ClippyJobs.McpServer.Application.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Application_project_references_only_its_domain()
    {
        var references = References(["ProjectReference"]);

        Assert.Equal(["..\\ClippyJobs.McpServer.Domain\\ClippyJobs.McpServer.Domain.csproj"], references);
    }

    [Fact]
    public void Application_project_references_only_the_dependency_injection_and_options_abstractions_as_packages()
    {
        var packages = References(["PackageReference", "FrameworkReference"]).Order(StringComparer.Ordinal);

        Assert.Equal(["Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Options"], packages);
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
