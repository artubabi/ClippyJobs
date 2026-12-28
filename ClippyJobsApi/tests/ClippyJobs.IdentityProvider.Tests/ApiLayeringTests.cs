namespace ClippyJobs.IdentityProvider.Tests;

public class ApiLayeringTests
{
    private static readonly string[] PersistenceTypes = ["IdpDbContext", "UserManager", "RoleManager", "IUserDirectory", "IdentityUserDirectory", "IClientDirectory", "OpenIddictClientDirectory"];
    private static readonly string[] ProjectsOutsideInfrastructure = ["ClippyJobs.IdentityProvider.Api", "ClippyJobs.IdentityProvider.Application", "ClippyJobs.IdentityProvider.Domain"];

    [Fact]
    public void Api_project_composes_services_but_uses_no_db_context_or_repository()
    {
        var offenders = SourceFiles("ClippyJobs.IdentityProvider.Api")
            .SelectMany(file => PersistenceTypes.Where(type => File.ReadAllText(file).Contains(type, StringComparison.Ordinal)).Select(type => $"{Path.GetFileName(file)}: {type}"));

        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("PasswordHasher")]
    [InlineData("Microsoft.AspNetCore.Identity")]
    [InlineData("ExportPkcs8PrivateKeyPem")]
    [InlineData("RSA.Create(2048")]
    public void Password_hashing_and_key_generation_happen_only_in_infrastructure(string marker)
    {
        var offenders = ProjectsOutsideInfrastructure
            .SelectMany(SourceFiles)
            .Where(file => File.ReadAllText(file).Contains(marker, StringComparison.Ordinal));

        Assert.Empty(offenders);
    }

    private static IEnumerable<string> SourceFiles(string project)
    {
        var files = Directory.EnumerateFiles(Path.Combine(FindApiRoot(), "src", project), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(files);
        return files;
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
