using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClippyJobs.Api.IntegrationTests.Security;

/// <summary>
/// Task 17 (arc42 8.5.1): the security headers that nginx sends (arc42 8.4.6), checked on the configuration files that the image copies, including
/// that every location includes the header files.
/// The headers were additionally verified against a running nginx container, and the PDF preview under the policy in headless Chromium (arc42 8.5.3, M2). The policy itself is documented in content-security-policy.conf and arc42 8.4.6.
/// </summary>
public partial class NginxSecurityHeadersTests
{
    private static readonly string AppDirectory = RepositoryRoot.Directory("ClippyJobsApp");

    private static string Read(string name) => File.ReadAllText(Path.Combine(AppDirectory, name));

    /// <summary>The locations of all servers in the file, named "port location".</summary>
    private static Dictionary<string, string> Locations() =>
        Read("nginx.conf").Split("server {").Skip(1)
            .SelectMany(server => LocationBlock().Matches(server).Select(match => (Name: $"{ListenPort().Match(server).Groups["port"].Value} {match.Groups["head"].Value.Trim()}", Body: match.Groups["body"].Value)))
            .ToDictionary(location => location.Name, location => location.Body);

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
    [InlineData("Permissions-Policy", "camera=(), microphone=(), geolocation=()")]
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
        Assert.Equal(["'none'"], policy["object-src"]);
        Assert.Equal(["'self'", "'unsafe-inline'"], policy["style-src"]);
        Assert.Equal(policy.Keys.Where(key => policy[key].Contains("blob:")).Order(StringComparer.Ordinal), ["frame-src"]);
        Assert.Equal(policy.Keys.Where(key => policy[key].Contains("'unsafe-inline'")).Order(StringComparer.Ordinal), ["style-src"]);
    }

    [Fact]
    public void Every_serving_location_includes_the_security_headers_and_the_spa_locations_the_policy()
    {
        var locations = Locations();

        var serving = locations.Where(location => location.Value.Contains("proxy_pass", StringComparison.Ordinal) || location.Value.Contains("try_files", StringComparison.Ordinal) || location.Value.Contains("return 301", StringComparison.Ordinal)).ToList();
        Assert.Equal(9, serving.Count);
        Assert.All(serving, location => Assert.Contains("include /etc/nginx/security-headers.conf;", location.Value, StringComparison.Ordinal));
        var spa = serving.Where(location => location.Value.Contains("try_files", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, spa.Count);
        var proxied = serving.Where(location => location.Value.Contains("proxy_pass", StringComparison.Ordinal)).ToList();
        Assert.All(proxied, location => Assert.Contains("proxy_hide_header X-Content-Type-Options;", location.Value, StringComparison.Ordinal));
        Assert.All(spa, location => Assert.Contains("include /etc/nginx/content-security-policy.conf;", location.Value, StringComparison.Ordinal));
    }

    [Fact]
    public void Only_the_assistant_chat_and_the_own_address_of_the_api_wait_longer_and_the_chat_gets_no_content_security_policy()
    {
        var locations = Locations();

        var chat = locations["443 = /api/assistant/chat"];
        Assert.Contains($"proxy_read_timeout {ClippyJobs.Core.Application.Assistant.AssistantOptions.NginxReadTimeoutSeconds}s;", chat, StringComparison.Ordinal);
        Assert.Contains("rewrite ^/api/(.*)$ /$1 break;", chat, StringComparison.Ordinal);
        Assert.DoesNotContain("content-security-policy.conf", chat, StringComparison.Ordinal);
        // "ng serve" sends the questions to the own address of the API
        Assert.Equal(
            ["443 = /api/assistant/chat", "5001 /"],
            locations.Where(location => location.Value.Contains("proxy_read_timeout", StringComparison.Ordinal)).Select(location => location.Key).Order(StringComparer.Ordinal));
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

    [GeneratedRegex(@"listen (?<port>\d+) ssl;")]
    private static partial Regex ListenPort();

    [GeneratedRegex("location\\s+(?<head>(?:\"[^\"]*\"|[^{\"])+)\\{(?<body>[^}]*)\\}")]
    private static partial Regex LocationBlock();
}
