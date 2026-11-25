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
    public void Domain_does_not_depend_on_frameworks_or_other_core_projects()
    {
        var result = Types.InAssembly(typeof(AssemblyMarker).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(ForbiddenDependencies)
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }
}
