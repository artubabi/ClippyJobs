using System.Xml.Linq;
using NetArchTest.Rules;

namespace ClippyJobs.Core.Domain.Tests;

public class ArchitectureTests
{
    private static readonly string[] ForbiddenDependencies =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "ClippyJobs.Core.Application",
        "ClippyJobs.Core.Infrastructure",
        "ClippyJobs.Api",
    ];

    [Fact]
    public void Domain_types_do_not_depend_on_frameworks_or_other_core_projects()
    {
        var result = Types.InAssembly(typeof(AssemblyMarker).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(ForbiddenDependencies)
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Domain_project_references_only_the_common_abstractions()
    {
        var csproj = Path.Combine(FindApiRoot(), "src", "ClippyJobs.Core.Domain", "ClippyJobs.Core.Domain.csproj");

        var references = XDocument.Load(csproj)
            .Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference")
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
