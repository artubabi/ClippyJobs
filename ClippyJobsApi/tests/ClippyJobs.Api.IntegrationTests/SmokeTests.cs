using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ClippyJobs.Api.IntegrationTests;

public class SmokeTests(WebApplicationFactory<AssemblyMarker> factory) : IClassFixture<WebApplicationFactory<AssemblyMarker>>
{
    [Fact]
    public async Task Get_root_returns_200()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
