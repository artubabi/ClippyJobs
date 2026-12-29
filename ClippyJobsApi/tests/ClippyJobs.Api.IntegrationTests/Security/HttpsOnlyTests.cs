using System.Text.RegularExpressions;

namespace ClippyJobs.Api.IntegrationTests.Security;

/// <summary>Task 38 (arc42 7.1): nothing is served or called over plain HTTP, checked on the files that docker compose uses.</summary>
public partial class HttpsOnlyTests
{
    private static readonly string Nginx = File.ReadAllText(Path.Combine(RepositoryRoot.Directory("ClippyJobsApp"), "nginx.conf"));

    private static readonly string Compose = File.ReadAllText(Path.Combine(RepositoryRoot.Directory("ClippyJobsApp"), "..", "docker-compose.yml"));

    [Fact]
    public void Nginx_listens_with_tls_only_and_redirects_plain_http_to_the_same_port()
    {
        Assert.Equal(["listen 5001 ssl;", "listen 5002 ssl;", "listen 443 ssl;"], Listen().Matches(Nginx).Select(match => match.Value.Trim()));
        Assert.Contains("ssl_protocols TLSv1.2 TLSv1.3;", Nginx, StringComparison.Ordinal);
        // Outside of the servers, so that it applies to every one of them
        Assert.True(Nginx.IndexOf("error_page", StringComparison.Ordinal) < Nginx.IndexOf("server {", StringComparison.Ordinal));
        Assert.Single(Regex.Matches(Nginx, @"^\s*error_page ", RegexOptions.Multiline));
        Assert.Contains("error_page 497 =301 https://$http_host$request_uri;", Nginx, StringComparison.Ordinal);
    }

    [Fact]
    public void Nginx_checks_the_certificate_of_every_upstream()
    {
        Assert.Contains("proxy_ssl_verify on;", Nginx, StringComparison.Ordinal);
        Assert.Contains("proxy_ssl_trusted_certificate /certs/ca.crt;", Nginx, StringComparison.Ordinal);
        Assert.DoesNotContain("proxy_ssl_verify off", Nginx, StringComparison.Ordinal);
        Assert.Equal(["https://api:8443", "https://api:8443", "https://api:8443", "https://idp:8443", "https://idp:8443"], Upstream().Matches(Nginx).Select(match => match.Groups["url"].Value).Order(StringComparer.Ordinal));
    }

    /// <summary>The header applies to the host name without the port, so it would break other projects on localhost (arc42 8.4.6).</summary>
    [Fact]
    public void Nginx_sends_no_strict_transport_security() =>
        Assert.DoesNotContain("add_header Strict-Transport-Security", Nginx + File.ReadAllText(Path.Combine(RepositoryRoot.Directory("ClippyJobsApp"), "security-headers.conf")), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Compose_has_no_plain_http_address_or_port()
    {
        // The one exception is an address in the browser and no service: the redirect address of "ng serve"
        const string NgServeCallback = "Idp__Clients__3__RedirectUris__1: http://localhost:4200/auth/callback";
        Assert.DoesNotContain("http://", Compose.Replace(NgServeCallback, string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain(":8080", Compose, StringComparison.Ordinal);
        Assert.DoesNotContain("RequireHttpsMetadata", Compose, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Count(Compose, "ASPNETCORE_HTTP_PORTS: \"\""));
        // On this machine only, because the passwords of the demo users are public
        Assert.Equal(["127.0.0.1:5001:5001", "127.0.0.1:5002:5002", "127.0.0.1:8443:443"], PublishedPort().Matches(Compose).Select(match => match.Groups["port"].Value).Order(StringComparer.Ordinal));
    }

    [GeneratedRegex(@"^\s*listen [^;]+;", RegexOptions.Multiline)]
    private static partial Regex Listen();

    [GeneratedRegex(@"set \$\w+_upstream (?<url>\S+);")]
    private static partial Regex Upstream();

    [GeneratedRegex("- \"(?<port>(?:[\\d.]+:)?\\d+:\\d+)\"")]
    private static partial Regex PublishedPort();
}
