using System.Xml.Linq;

namespace ClippyJobs.Common.Abstractions.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Abstractions_project_has_no_package_or_project_references()
    {
        var csproj = Path.Combine(FindApiRoot(), "src", "ClippyJobs.Common.Abstractions", "ClippyJobs.Common.Abstractions.csproj");

        var references = XDocument.Load(csproj)
            .Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference" or "FrameworkReference")
            .Select(e => (string?)e.Attribute("Include"))
            .ToList();

        Assert.Empty(references);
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
