using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClippyJobs.Api.IntegrationTests.Security;

/// <summary>
/// Task 17 (arc42 8.5.1): the security headers that nginx sends, checked on the configuration files that the image copies. Because nginx
/// does not inherit <c>add_header</c> into a location with its own, the test also checks that every location includes the header files.
/// The headers were additionally verified against a running nginx container (see the verification table in arc42 8.5.3).
/// </summary>
public partial class NginxSecurityHeadersTests
{
    private static readonly string AppDirectory = FindAppDirectory();

    private static string FindAppDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "ClippyJobsApp");
            if (File.Exists(Path.Combine(candidate, "nginx.conf")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("ClippyJobsApp/nginx.conf was not found above the test directory.");
    }

    private static string Read(string name) => File.ReadAllText(Path.Combine(AppDirectory, name));

    private static Dictionary<string, string> Locations() =>
        LocationBlock().Matches(Read("nginx.conf")).ToDictionary(match => match.Groups["head"].Value.Trim(), match => match.Groups["body"].Value);

    private static Dictionary<string, string[]> ContentSecurityPolicy()
    {
        var policy = Regex.Match(Read("content-security-policy.conf"), "add_header Content-Security-Policy \"(?<policy>[^\"]+)\" always;");
        Assert.True(policy.Success, "content-security-policy.conf must add the header with `always`");
        return policy.Groups["policy"].Value
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(directive => directive.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(parts => parts[0], parts => parts[1..]);
    }

    [Theory]
    [InlineData("X-Content-Type-Options", "nosniff")]
    [InlineData("Referrer-Policy", "no-referrer")]
    [InlineData("X-Frame-Options", "DENY")]
    public void The_security_headers_are_sent_on_every_response_including_errors(string header, string value) =>
        Assert.Contains($"add_header {header} \"{value}\" always;", Read("security-headers.conf"), StringComparison.Ordinal);

    [Fact]
    public void The_content_security_policy_allows_only_the_own_origin_and_no_inline_or_eval_script()
    {
        var policy = ContentSecurityPolicy();

        Assert.Equal(["'self'"], policy["default-src"]);
        Assert.Equal(["'self'"], policy["script-src"]);
        Assert.Equal(["'self'"], policy["connect-src"]);
        Assert.Equal(["'none'"], policy["frame-ancestors"]);
        Assert.Contains("'self'", policy["base-uri"]);
        Assert.Contains("'self'", policy["form-action"]);
        Assert.All(policy, directive => Assert.DoesNotContain(directive.Value, source => source is "*" or "'unsafe-eval'" || source.StartsWith("http", StringComparison.Ordinal)));
        Assert.DoesNotContain("'unsafe-inline'", policy["script-src"]);
    }

    [Fact]
    public void Only_the_cv_preview_may_use_blob_frames_and_only_styles_may_be_inline()
    {
        var policy = ContentSecurityPolicy();

        Assert.Equal(["'self'", "blob:"], policy["frame-src"]);
        Assert.Equal(["'self'", "'unsafe-inline'"], policy["style-src"]);
        Assert.Equal(policy.Keys.Where(key => policy[key].Contains("blob:")).Order(StringComparer.Ordinal), ["frame-src", "object-src"]);
        Assert.Equal(policy.Keys.Where(key => policy[key].Contains("'unsafe-inline'")).Order(StringComparer.Ordinal), ["style-src"]);
    }

    [Fact]
    public void Every_serving_location_includes_the_security_headers_and_the_spa_locations_the_policy()
    {
        var locations = Locations();

        var serving = locations.Where(location => location.Value.Contains("proxy_pass", StringComparison.Ordinal) || location.Value.Contains("try_files", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, serving.Count);
        Assert.All(serving, location => Assert.Contains("include /etc/nginx/security-headers.conf;", location.Value, StringComparison.Ordinal));
        var spa = serving.Where(location => location.Value.Contains("try_files", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, spa.Count);
        Assert.All(spa, location => Assert.Contains("include /etc/nginx/content-security-policy.conf;", location.Value, StringComparison.Ordinal));
    }

    [Fact]
    public void The_image_copies_the_header_files_to_where_nginx_includes_them_from()
    {
        var dockerfile = Read("Dockerfile");

        Assert.Contains("COPY security-headers.conf content-security-policy.conf /etc/nginx/", dockerfile, StringComparison.Ordinal);
    }

    [Fact]
    public void The_production_build_does_not_inline_the_critical_css_loader_script()
    {
        using var angular = JsonDocument.Parse(Read("angular.json"));
        var production = angular.RootElement.GetProperty("projects").GetProperty("clippy-jobs-app").GetProperty("architect").GetProperty("build").GetProperty("configurations").GetProperty("production");

        Assert.False(production.GetProperty("optimization").GetProperty("styles").GetProperty("inlineCritical").GetBoolean());
    }

    [GeneratedRegex("location\\s+(?<head>(?:\"[^\"]*\"|[^{\"])+)\\{(?<body>[^}]*)\\}")]
    private static partial Regex LocationBlock();
}
