using System.Xml.Linq;

namespace ClippyJobs.IdentityProvider.Application.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Application_project_references_only_its_domain_and_no_persistence_or_protocol_package()
    {
        var csproj = Path.Combine(FindApiRoot(), "src", "ClippyJobs.IdentityProvider.Application", "ClippyJobs.IdentityProvider.Application.csproj");

        var references = XDocument.Load(csproj)
            .Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference" or "FrameworkReference")
            .Select(e => (string?)e.Attribute("Include"))
            .ToList();

        Assert.Equal(["..\\ClippyJobs.IdentityProvider.Domain\\ClippyJobs.IdentityProvider.Domain.csproj"], references.Where(r => r!.StartsWith("..", StringComparison.Ordinal)));
        Assert.DoesNotContain(references, r => r!.Contains("EntityFramework", StringComparison.Ordinal) || r.Contains("OpenIddict", StringComparison.Ordinal) || r.Contains("AspNetCore", StringComparison.Ordinal));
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
