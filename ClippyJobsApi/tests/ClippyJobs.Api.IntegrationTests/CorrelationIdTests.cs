using System.Net;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class CorrelationIdTests(ClippyJobsApiFactory factory)
{
    private const string Header = "X-Correlation-Id";

    [Fact]
    public async Task Generates_correlation_id_when_missing()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/", CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(response.Headers.GetValues(Header).Single()));
    }

    [Fact]
    public async Task Echoes_incoming_correlation_id()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add(Header, "abc-123");

        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal("abc-123", response.Headers.GetValues(Header).Single());
    }

    [Fact]
    public async Task Replaces_unsafe_incoming_correlation_id()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation(Header, "bad value with spaces");

        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.NotEqual("bad value with spaces", response.Headers.GetValues(Header).Single());
    }

    [Fact]
    public async Task Is_present_on_error_responses()
    {
        using var client = factory.CreateAuthenticatedClient([]);

        using var response = await client.GetAsync("/test/unexpected", CancellationToken.None);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.True(response.Headers.Contains(Header));
    }

    [Fact]
    public async Task Request_log_line_carries_the_same_correlation_id()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add(Header, "req-log-42");

        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.Contains(
            factory.LogSink.Events,
            e => e.MessageTemplate.Text.StartsWith("HTTP", StringComparison.Ordinal)
                 && e.Properties.TryGetValue("CorrelationId", out var id) && id.ToString() == "\"req-log-42\"");
    }
}
