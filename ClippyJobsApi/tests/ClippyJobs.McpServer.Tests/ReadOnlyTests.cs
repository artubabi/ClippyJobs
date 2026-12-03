using System.Reflection;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Infrastructure.Api;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The server is read-only by construction: the client has GET only, and the handler chain refuses every other method.</summary>
public class ReadOnlyTests : IClassFixture<McpServerFactory>
{
    private readonly McpServerFactory _factory;

    public ReadOnlyTests(McpServerFactory factory)
    {
        _factory = factory;
        _ = factory.Server;
    }

    public static TheoryData<string> WritingMethods() => ["POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];

    [Theory]
    [MemberData(nameof(WritingMethods))]
    public async Task Any_method_but_get_is_refused_before_it_reaches_the_api(string method)
    {
        using var scope = _factory.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IRecruiterApi));
        var before = _factory.Api.Requests.Count;

        using var request = new HttpRequestMessage(new HttpMethod(method), "job-postings");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendAsync(request, CancellationToken.None));

        Assert.Contains("read-only", exception.Message, StringComparison.Ordinal);
        Assert.Equal(before, _factory.Api.Requests.Count);
    }

    [Fact]
    public async Task Get_passes_the_guard()
    {
        using var scope = _factory.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IRecruiterApi));
        _factory.Api.Json("/read-only-probe", "[]");

        using var response = await client.GetAsync(new Uri("read-only-probe", UriKind.Relative), CancellationToken.None);

        Assert.True(response.IsSuccessStatusCode);
    }

    [Fact]
    public void The_api_client_offers_get_only()
    {
        var methods = typeof(ClippyJobsApiClient).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(method => method.Name);

        Assert.Equal(["GetAsync"], methods);
    }

    [Fact]
    public void The_api_port_offers_get_only()
    {
        var methods = typeof(IRecruiterApi).GetMethods().Select(method => method.Name);

        Assert.Equal(["GetAsync"], methods);
    }
}
