using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace ClippyJobs.McpServer.Tests;

/// <summary>Stands in for the identity provider's token endpoint: gives a signed API token per subject token and records every exchange.</summary>
public sealed class FakeIdp
{
    private readonly ConcurrentDictionary<string, string> _issued = new(StringComparer.Ordinal);

    public ConcurrentQueue<IReadOnlyDictionary<string, string>> Exchanges { get; } = new();

    /// <summary>An answer to play instead of a token.</summary>
    public Func<HttpResponseMessage>? Failure { get; set; }

    /// <summary>The API token the subject token was exchanged for.</summary>
    public string IssuedFor(string subjectToken) => _issued[subjectToken];

    public HttpMessageHandler CreateHandler() => new Handler(this);

    private sealed class Handler(FakeIdp idp) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken)).ToDictionary(pair => pair.Key, pair => pair.Value.ToString());
            idp.Exchanges.Enqueue(form);
            if (idp.Failure is { } failure)
            {
                return failure();
            }

            var token = idp._issued.GetOrAdd(form["subject_token"], _ => TestTokens.Create($"api-{Guid.NewGuid():N}", audience: form["audience"], scope: form["scope"]));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"access_token":"{{token}}","token_type":"Bearer","expires_in":120}""", Encoding.UTF8, "application/json"),
            };
        }
    }
}
