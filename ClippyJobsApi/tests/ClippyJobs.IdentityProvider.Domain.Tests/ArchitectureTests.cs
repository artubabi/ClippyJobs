using System.Xml.Linq;

namespace ClippyJobs.IdentityProvider.Domain.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Domain_project_references_only_the_common_abstractions()
    {
        var csproj = Path.Combine(FindApiRoot(), "src", "ClippyJobs.IdentityProvider.Domain", "ClippyJobs.IdentityProvider.Domain.csproj");

        var references = XDocument.Load(csproj)
            .Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference" or "FrameworkReference")
            .Select(e => (string?)e.Attribute("Include"))
            .ToList();

        Assert.Equal(["..\\ClippyJobs.Common.Abstractions\\ClippyJobs.Common.Abstractions.csproj"], references);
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
