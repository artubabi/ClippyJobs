using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Stands in for the identity provider's token endpoint and records the exchanges the API asks for.</summary>
public sealed class FakeTokenEndpoint
{
    public const string ClientSecret = "test-client-secret-0123456789abcdef-012345";
    public const string ExchangedToken = "EXCHANGED-TOKEN-MARKER-4d1c";

    public ConcurrentQueue<IReadOnlyDictionary<string, string>> Exchanges { get; } = new();

    /// <summary>The status to answer with. The test that sets it uses an own instance.</summary>
    public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

    public HttpMessageHandler CreateHandler() => new Handler(this);

    private sealed class Handler(FakeTokenEndpoint endpoint) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
            endpoint.Exchanges.Enqueue(form.ToDictionary(pair => pair.Key, pair => pair.Value.ToString()));
            var body = endpoint.Status == HttpStatusCode.OK
                ? $$"""{"access_token":"{{ExchangedToken}}","token_type":"Bearer","expires_in":600}"""
                : """{"error":"server_error"}""";
            return new HttpResponseMessage(endpoint.Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
