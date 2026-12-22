using System.Net;
using System.Text;
using ClippyJobs.Common.Correlation;
using ClippyJobs.Common.TokenExchange;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Common.Tests;

/// <summary>The RFC 8693 client of the hosts that exchange tokens (arc42 8.3), run through its production registration.</summary>
public class TokenExchangeClientTests
{
    private const string SubjectToken = "SUBJECT-TOKEN-MARKER-71";
    private const string IssuedToken = "ISSUED-TOKEN-MARKER-72";
    private const string Secret = "client-secret-client-secret-client-secret";

    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Sends_the_rfc_8693_parameters_and_returns_the_token_with_its_expiry()
    {
        var handler = new StubHandler(() => Json(HttpStatusCode.OK, $$"""{"access_token":"{{IssuedToken}}","token_type":"Bearer","expires_in":120}"""));
        await using var provider = Build(handler);

        var token = await provider.GetRequiredService<TokenExchangeClient>().ExchangeAsync(SubjectToken, CancellationToken.None);

        Assert.Equal(new ExchangedToken(IssuedToken, Now.AddSeconds(120)), token);
        Assert.DoesNotContain(IssuedToken, token.ToString(), StringComparison.Ordinal);
        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Post, "http://idp.test/connect/token"), (request.Method, request.RequestUri!.ToString()));
        Assert.Equal("corr-exchange", request.Headers.GetValues("X-Correlation-Id").Single());
        var form = body.Split('&').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => WebUtility.UrlDecode(pair[1])!);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
                ["client_id"] = "first",
                ["client_secret"] = Secret,
                ["subject_token"] = SubjectToken,
                ["subject_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
                ["audience"] = "second",
                ["scope"] = "second:read",
            },
            form);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""", true)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_target"}""", false)]
    [InlineData(HttpStatusCode.BadRequest, "not json", false)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}""", false)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", false)]
    [InlineData(HttpStatusCode.InternalServerError, "", false)]
    [InlineData(HttpStatusCode.OK, "not json", false)]
    [InlineData(HttpStatusCode.OK, "{}", false)]
    [InlineData(HttpStatusCode.OK, """{"access_token":"x","expires_in":0}""", false)]
    public async Task An_answer_without_a_token_is_a_failure_that_tells_a_refused_subject_apart(HttpStatusCode status, string body, bool subjectRefused)
    {
        await using var provider = Build(new StubHandler(() => Json(status, body)));

        var exception = await Assert.ThrowsAsync<TokenExchangeException>(() =>
            provider.GetRequiredService<TokenExchangeClient>().ExchangeAsync(SubjectToken, CancellationToken.None));

        Assert.Equal(subjectRefused, exception.SubjectRefused);
    }

    [Fact]
    public async Task An_unreachable_identity_provider_is_a_failure_and_a_cancelled_caller_is_not()
    {
        await using var refusing = Build(new StubHandler(() => throw new HttpRequestException("connection refused")));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var exception = await Assert.ThrowsAsync<TokenExchangeException>(() =>
            refusing.GetRequiredService<TokenExchangeClient>().ExchangeAsync(SubjectToken, CancellationToken.None));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            refusing.GetRequiredService<TokenExchangeClient>().ExchangeAsync(SubjectToken, cancelled.Token));

        Assert.False(exception.SubjectRefused);
    }

    [Fact]
    public async Task No_token_and_no_secret_is_logged_even_at_trace_level()
    {
        var logs = new CapturingProvider();
        await using var working = Build(new StubHandler(() => Json(HttpStatusCode.OK, $$"""{"access_token":"{{IssuedToken}}","expires_in":120}""")), logs);
        await using var failing = Build(new StubHandler(() => Json(HttpStatusCode.BadRequest, $$"""{"error":"invalid_grant","error_description":"{{SubjectToken}}"}""")), logs);

        await working.GetRequiredService<TokenExchangeClient>().ExchangeAsync(SubjectToken, CancellationToken.None);
        var exception = await Assert.ThrowsAsync<TokenExchangeException>(() =>
            failing.GetRequiredService<TokenExchangeClient>().ExchangeAsync(SubjectToken, CancellationToken.None));

        var text = string.Join('\n', [.. logs.Lines, exception.ToString()]);
        Assert.Contains("400", text, StringComparison.Ordinal);
        Assert.All([SubjectToken, IssuedToken, Secret], secret => Assert.DoesNotContain(secret, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("too-short-secret")]
    public async Task A_missing_or_short_secret_is_refused_without_naming_it(string? secret)
    {
        await using var provider = Build(new StubHandler(() => Json(HttpStatusCode.OK, "{}")), secret: secret);

        var exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<TokenExchangeSettings>>().Value);

        Assert.Contains("ClientSecret", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(secret ?? "\0", exception.Message, StringComparison.Ordinal);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static ServiceProvider Build(StubHandler handler, CapturingProvider? logs = null, string? secret = Secret)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["TokenExchange:ClientSecret"] = secret }).Build();
        var services = new ServiceCollection();
        services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Trace);
            if (logs is not null)
            {
                logging.AddProvider(logs);
            }
        });
        services.AddSingleton<ICorrelationIdAccessor, FixedCorrelation>();
        services.AddSingleton<TimeProvider>(new FixedClock());
        services.AddTokenExchangeClient(configuration, settings =>
            {
                settings.TokenEndpoint = new Uri("http://idp.test/connect/token");
                settings.ClientId = "first";
                settings.Audience = "second";
                settings.Scope = "second:read";
            })
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FixedCorrelation : ICorrelationIdAccessor
    {
        public string? CorrelationId => "corr-exchange";
    }

    private sealed class StubHandler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add((request, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return respond();
        }
    }

    private sealed class CapturingProvider : ILoggerProvider, ILogger
    {
        public List<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose()
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add($"{formatter(state, exception)} {exception}");
    }
}
