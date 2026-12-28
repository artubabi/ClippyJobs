namespace ClippyJobs.IdentityProvider.Tests;

public class DomainAgnosticTests
{
    private static readonly string[] ForbiddenWords = ["Recruiter", "Agent", "Auditor"];

    [Fact]
    public void Identity_provider_projects_do_not_contain_domain_role_names()
    {
        var srcDirectory = Path.Combine(FindApiRoot(), "src");
        var files = Directory.GetDirectories(srcDirectory, "ClippyJobs.IdentityProvider.*")
            .SelectMany(project => Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => Path.GetExtension(file) is ".cs" or ".json" or ".csproj" or ".sql")
            .ToList();

        Assert.NotEmpty(files);
        var offenders = files.Where(file => ForbiddenWords.Any(word => File.ReadAllText(file).Contains(word, StringComparison.OrdinalIgnoreCase)));
        Assert.Empty(offenders);
    }

    [Fact]
    public void Identity_provider_migration_scripts_do_not_contain_domain_role_names()
    {
        var scripts = Directory.GetFiles(Path.Combine(FindApiRoot(), "src", "ClippyJobs.DbMigrator", "Scripts", "Idp"), "*.sql");

        Assert.NotEmpty(scripts);
        Assert.DoesNotContain(scripts, script => ForbiddenWords.Any(word => File.ReadAllText(script).Contains(word, StringComparison.OrdinalIgnoreCase)));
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
