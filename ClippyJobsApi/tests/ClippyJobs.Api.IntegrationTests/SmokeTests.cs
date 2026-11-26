using System.Net;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class SmokeTests(ClippyJobsApiFactory factory)
{
    [Fact]
    public async Task Get_root_returns_200()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
