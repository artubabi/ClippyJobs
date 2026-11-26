using System.Net;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class HealthTests(ClippyJobsApiFactory factory)
{
    [Fact]
    public async Task Health_endpoint_is_healthy_when_the_database_is_reachable()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(CancellationToken.None));
    }
}
