using System.Net;
using System.Text.Json;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class ErrorHandlingTests(ClippyJobsApiFactory factory)
{
    [Theory]
    [InlineData("/test/friendly", HttpStatusCode.UnprocessableEntity, "test.friendly")]
    [InlineData("/test/friendly-fields", HttpStatusCode.UnprocessableEntity, "test.fields")]
    [InlineData("/test/not-found", HttpStatusCode.NotFound, "test.not_found")]
    [InlineData("/test/conflict", HttpStatusCode.Conflict, "test.conflict")]
    [InlineData("/test/validation", HttpStatusCode.BadRequest, "validation_failed")]
    [InlineData("/test/bad-request", HttpStatusCode.BadRequest, "validation_failed")]
    [InlineData("/test/unexpected", HttpStatusCode.InternalServerError, "unexpected_error")]
    [InlineData("/test/unauthorized", HttpStatusCode.Unauthorized, "auth.unauthenticated")]
    [InlineData("/test/forbidden", HttpStatusCode.Forbidden, "auth.forbidden")]
    [InlineData("/test/too-many-requests", HttpStatusCode.TooManyRequests, "rate_limit.exceeded")]
    public async Task Maps_exception_to_status_and_problem_details(string path, HttpStatusCode status, string code)
    {
        using var client = factory.CreateAuthenticatedClient([]);

        using var response = await client.GetAsync(path, CancellationToken.None);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = await ReadBodyAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal((int)status, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(response.Headers.GetValues("X-Correlation-Id").Single(), body.RootElement.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Includes_field_errors()
    {
        using var client = factory.CreateAuthenticatedClient([]);

        using var response = await client.GetAsync("/test/friendly-fields", CancellationToken.None);

        using var body = await ReadBodyAsync(response);
        Assert.Equal("required", body.RootElement.GetProperty("errors").GetProperty("title")[0].GetString());
    }

    [Theory]
    [InlineData("/test/unexpected")]
    [InlineData("/test/bad-request")]
    public async Task Does_not_leak_exception_details(string path)
    {
        using var client = factory.CreateAuthenticatedClient([]);

        using var response = await client.GetAsync(path, CancellationToken.None);

        var text = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.DoesNotContain("secret detail", text, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", text, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logs_unexpected_exception_at_error_level_with_correlation_id()
    {
        using var client = factory.CreateAuthenticatedClient([]);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/test/unexpected");
        request.Headers.Add("X-Correlation-Id", "log-check-1");

        using var response = await client.SendAsync(request, CancellationToken.None);

        var error = Assert.Single(
            factory.LogSink.Events,
            e => e.Exception is InvalidOperationException && e.Properties.TryGetValue("CorrelationId", out var id) && id.ToString() == "\"log-check-1\"");
        Assert.Equal(Serilog.Events.LogEventLevel.Error, error.Level);
    }

    private static async Task<JsonDocument> ReadBodyAsync(HttpResponseMessage response) =>
        await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(CancellationToken.None), cancellationToken: CancellationToken.None);
}
