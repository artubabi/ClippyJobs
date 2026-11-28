using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Hosting.Tests;

public sealed class ForwardedHeadersTests
{
    private static async Task<string> ClientIpAsync(string peer, string? forwardedFor, IReadOnlyList<string> trustedProxies)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(trustedProxies.Select((proxy, index) => KeyValuePair.Create<string, string?>($"ForwardedHeaders:KnownProxies:{index}", proxy)));
        builder.Services.AddClippyJobsHosting();
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            return next(context);
        });
        app.UseForwardedHeaders();
        app.MapGet("/ip", (HttpContext context) => context.Connection.RemoteIpAddress?.ToString());
        await app.StartAsync();

        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ip");
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        using var response = await client.SendAsync(request, CancellationToken.None);
        return await response.Content.ReadAsStringAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_configured_proxy_is_trusted_and_the_forwarded_client_is_used()
    {
        Assert.Equal("203.0.113.9", await ClientIpAsync("172.29.250.10", "203.0.113.9", ["172.29.250.10"]));
    }

    [Fact]
    public async Task A_peer_that_is_not_the_configured_proxy_cannot_choose_its_address()
    {
        Assert.Equal("172.29.250.1", await ClientIpAsync("172.29.250.1", "203.0.113.9", ["172.29.250.10"]));
    }

    [Fact]
    public async Task With_configured_proxies_other_private_peers_are_not_trusted_either()
    {
        Assert.Equal("10.1.2.3", await ClientIpAsync("10.1.2.3", "203.0.113.9", ["172.29.250.10"]));
    }

    [Fact]
    public async Task A_client_cannot_prepend_its_own_entry_when_the_proxy_appends_the_real_address()
    {
        Assert.Equal("198.51.100.7", await ClientIpAsync("172.29.250.10", "1.2.3.4, 198.51.100.7", ["172.29.250.10"]));
    }

    [Fact]
    public async Task Without_a_header_the_peer_is_the_client()
    {
        Assert.Equal("172.29.250.10", await ClientIpAsync("172.29.250.10", null, ["172.29.250.10"]));
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.4.4")]
    [InlineData("192.168.1.20")]
    [InlineData("127.0.0.1")]
    public async Task Without_configuration_private_peers_are_trusted_for_local_runs(string peer)
    {
        Assert.Equal("203.0.113.9", await ClientIpAsync(peer, "203.0.113.9", []));
    }

    [Fact]
    public async Task Without_configuration_a_public_peer_is_not_trusted()
    {
        Assert.Equal("198.51.100.20", await ClientIpAsync("198.51.100.20", "203.0.113.9", []));
    }
}
