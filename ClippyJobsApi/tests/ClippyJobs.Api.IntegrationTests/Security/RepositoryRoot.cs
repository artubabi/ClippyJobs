namespace ClippyJobs.Api.IntegrationTests.Security;

/// <summary>Finds the repository folders that the security checks read (configuration and sources).</summary>
public static class RepositoryRoot
{
    public static string Directory(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, name);
            if (System.IO.Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException($"{name} was not found above the test directory.");
    }
}
