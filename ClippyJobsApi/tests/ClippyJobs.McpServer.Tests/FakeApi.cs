using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace ClippyJobs.McpServer.Tests;

/// <summary>Stands in for the ClippyJobs API behind the typed client: answers by method and path and records every request it receives.</summary>
public sealed class FakeApi
{
    private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _routes = new(StringComparer.Ordinal);

    public sealed record Received(HttpMethod Method, string PathAndQuery, string? Authorization, string? CorrelationId);

    public ConcurrentQueue<Received> Requests { get; } = new();

    public Exception? Failure { get; set; }

    public TimeSpan Delay { get; set; }

    public void Json(string pathAndQuery, string json, HttpStatusCode status = HttpStatusCode.OK) =>
        _routes[pathAndQuery] = () => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public void Respond(string pathAndQuery, Func<HttpResponseMessage> response) => _routes[pathAndQuery] = response;

    public HttpMessageHandler CreateHandler() => new Handler(this);

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var pathAndQuery = request.RequestUri!.PathAndQuery;
        Requests.Enqueue(new Received(
            request.Method,
            pathAndQuery,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("X-Correlation-Id", out var values) ? values.Single() : null));

        if (Failure is not null)
        {
            throw Failure;
        }

        await Task.Delay(Delay, cancellationToken);
        return _routes.TryGetValue(pathAndQuery, out var response)
            ? response()
            : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"code":"not_mapped_in_fake_api"}""", Encoding.UTF8, "application/json") };
    }

    private sealed class Handler(FakeApi api) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => api.SendAsync(request, cancellationToken);
    }
}
