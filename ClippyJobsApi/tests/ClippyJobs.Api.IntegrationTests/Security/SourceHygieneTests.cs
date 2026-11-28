using System.Text.RegularExpressions;

namespace ClippyJobs.Api.IntegrationTests.Security;

/// <summary>
/// Task 17 (arc42 8.5.1 and 8.5.2): source scans for two rules that no behaviour test can show, because they are about code that does not exist:
/// no raw SQL (parameterised EF queries only) and no unencoded HTML from the model in the SPA.
/// Task 27 (arc42 2.4): no <c>params</c> parameter modifier in the API sources and tests.
/// </summary>
public partial class SourceHygieneTests
{
    private static IEnumerable<string> Files(string directory, string[] extensions, IReadOnlyList<string> excluded) =>
        System.IO.Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => extensions.Contains(Path.GetExtension(path), StringComparer.Ordinal))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj" or "node_modules" || excluded.Contains(part, StringComparer.Ordinal)));

    private static List<string> Occurrences(IEnumerable<string> files, IReadOnlyList<string> forbidden) =>
        [.. files.SelectMany(path => File.ReadLines(path)
            .Select((line, index) => (line, number: index + 1))
            .Where(entry => forbidden.Any(word => entry.line.Contains(word, StringComparison.Ordinal)))
            .Select(entry => $"{Path.GetFileName(path)}:{entry.number}: {entry.line.Trim()}"))];

    [Fact]
    public void The_api_hosts_build_no_raw_sql()
    {
        var sources = Files(RepositoryRoot.Directory("ClippyJobsApi/src"), [".cs"], ["ClippyJobs.DbMigrator"]);

        Assert.NotEmpty(sources);
        Assert.Empty(Occurrences(sources, ["FromSql", "ExecuteSql", "SqlQuery", "SqlCommand", "SqlConnection"]));
    }

    [Fact]
    public void The_spa_never_renders_html_and_trusts_one_resource_url_only()
    {
        var sources = Files(RepositoryRoot.Directory("ClippyJobsApp/src"), [".ts", ".html"], []).Where(path => !path.EndsWith(".spec.ts", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(sources);
        Assert.Empty(Occurrences(sources, ["innerHTML", "outerHTML", "bypassSecurityTrustHtml", "bypassSecurityTrustScript", "bypassSecurityTrustStyle", "bypassSecurityTrustUrl", "insertAdjacentHTML", "document.write", "eval("]));
        var trusted = Occurrences(sources, ["bypassSecurityTrustResourceUrl"]);
        Assert.Equal(["application-drawer.component.ts"], trusted.Select(entry => entry.Split(':')[0]));
    }

    [Fact]
    public void The_api_sources_and_tests_declare_no_params_parameters()
    {
        var files = Files(RepositoryRoot.Directory("ClippyJobsApi/src"), [".cs"], [])
            .Concat(Files(RepositoryRoot.Directory("ClippyJobsApi/tests"), [".cs"], []))
            .ToList();

        Assert.NotEmpty(files);
        Assert.Empty(files.SelectMany(path => File.ReadLines(path)
            .Select((line, index) => (line, number: index + 1))
            .Where(entry => ParamsModifier().IsMatch(StringLiteral().Replace(entry.line, "\"\"").Split("//")[0]))
            .Select(entry => $"{Path.GetFileName(path)}:{entry.number}: {entry.line.Trim()}")));
    }

    [GeneratedRegex(@"\bparams\s+[\w(]")]
    private static partial Regex ParamsModifier();

    [GeneratedRegex("\"(?:[^\"\\\\]|\\\\.)*\"")]
    private static partial Regex StringLiteral();
}
