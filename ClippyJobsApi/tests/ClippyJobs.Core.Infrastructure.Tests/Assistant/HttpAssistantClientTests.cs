using System.Net;
using System.Text;
using System.Text.Json;
using ClippyJobs.Common.Correlation;
using ClippyJobs.Core.Application.Assistant;
using ClippyJobs.Core.Domain.Assistant;
using ClippyJobs.Core.Infrastructure.Agent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.Core.Infrastructure.Tests.Assistant;

/// <summary>The client of the agent's assistant (arc42 5.3), run through its production registration.</summary>
public class HttpAssistantClientTests
{
    private const string ServiceKey = "service-key-service-key-service-key";

    private static readonly AssistantQuestion Question = new([new AssistantMessage("user", "What does Assessed mean?")], "pl", 85);

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            return await respond(request, cancellationToken);
        }
    }

    private sealed class FixedCorrelation : ICorrelationIdAccessor
    {
        public string? CorrelationId => "corr-assistant";
    }

    private sealed class CapturingProvider : ILoggerProvider
    {
        public List<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void Dispose()
        {
        }

        /// <summary>Every value of the structured state, as a structured sink would see it, not only the rendered message.</summary>
        private static string Flatten(object? value, int depth = 0) => value switch
        {
            null => string.Empty,
            string text => text,
            System.Collections.IEnumerable items when depth < 4 => string.Join(' ', items.Cast<object?>().Select(item => Flatten(item, depth + 1))),
            _ when value.GetType().IsGenericType && value.GetType().GetGenericTypeDefinition() == typeof(KeyValuePair<,>) =>
                $"{Flatten(value.GetType().GetProperty("Key")!.GetValue(value), depth + 1)}={Flatten(value.GetType().GetProperty("Value")!.GetValue(value), depth + 1)}",
            _ => value.ToString() ?? string.Empty,
        };

        private sealed class Logger(CapturingProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (provider.Lines)
                {
                    provider.Lines.Add($"{formatter(state, exception)} {Flatten(state)} {exception}");
                }
            }
        }
    }

    private static ServiceProvider Build(StubHandler handler, CapturingProvider? logs = null, string? apiKey = ServiceKey, int timeoutSeconds = 90)
    {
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
        services.Configure<AgentServiceOptions>(options =>
        {
            options.BaseUrl = "http://agent:8080";
            options.ApiKey = apiKey;
        });
        services.Configure<AssistantOptions>(options => options.RequestTimeoutSeconds = timeoutSeconds);
        services.AddAssistantClient().ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private static StubHandler Answering(HttpStatusCode status, string body) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));

    private static Task<AssistantAnswer> AskAsync(ServiceProvider provider, string token = "recruiter-token-1") =>
        provider.GetRequiredService<IAssistantClient>().AskAsync(Question, token, CancellationToken.None);

    [Fact]
    public async Task Posts_the_question_with_the_service_key_the_recruiters_token_and_the_correlation_id()
    {
        var handler = Answering(HttpStatusCode.OK, """
            {"answer":"An agent assessed it.","sources":[{"kind":"doc","label":"8.1","target":"docs/arc42/08-crosscutting-concepts.md"}],"limit":"budget","turns":3,"costUsd":0.12}
            """);
        await using var provider = Build(handler);

        var answer = await AskAsync(provider);

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://agent:8080/assistant", request.RequestUri!.ToString());
        Assert.Equal(ServiceKey, request.Headers.GetValues("X-Service-Key").Single());
        Assert.Equal("recruiter-token-1", request.Headers.GetValues("X-Recruiter-Token").Single());
        Assert.Equal("corr-assistant", request.Headers.GetValues("X-Correlation-Id").Single());
        Assert.Null(request.Headers.Authorization);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("pl", json.RootElement.GetProperty("language").GetString());
        Assert.Equal(85, json.RootElement.GetProperty("timeoutSeconds").GetInt32());
        Assert.Equal("user", json.RootElement.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Equal("An agent assessed it.", answer.Answer);
        Assert.Equal("doc", Assert.Single(answer.Sources).Kind);
        Assert.Equal(("budget", 3, 0.12m), (answer.Limit, answer.Turns, answer.CostUsd));
    }

    [Theory]
    [InlineData(HttpStatusCode.GatewayTimeout, """{"code":"assistant.timeout"}""", AssistantFailure.Timeout)]
    [InlineData(HttpStatusCode.BadGateway, """{"code":"assistant.tools_unavailable"}""", AssistantFailure.ToolsUnavailable)]
    [InlineData(HttpStatusCode.BadGateway, """{"code":"assistant.answer_withheld"}""", AssistantFailure.AnswerWithheld)]
    [InlineData(HttpStatusCode.BadGateway, """{"code":"assistant.failed"}""", AssistantFailure.AgentUnavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"code":"agent.not_configured"}""", AssistantFailure.AgentUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized, """{"detail":"unauthorized"}""", AssistantFailure.AgentUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError, "not json", AssistantFailure.AgentUnavailable)]
    [InlineData(HttpStatusCode.OK, "not json", AssistantFailure.AgentUnavailable)]
    public async Task An_answer_that_is_not_an_answer_maps_to_a_failure(HttpStatusCode status, string body, AssistantFailure expected)
    {
        await using var provider = Build(Answering(status, body));

        var exception = await Assert.ThrowsAsync<AssistantFailedException>(() => AskAsync(provider));

        Assert.Equal(expected, exception.Reason);
    }

    [Fact]
    public async Task An_unreachable_agent_is_unavailable_and_a_slow_one_is_a_timeout_without_a_retry()
    {
        var refused = new StubHandler((_, _) => throw new HttpRequestException("connection refused"));
        var slow = new StubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        await using var refusing = Build(refused);
        await using var waiting = Build(slow, timeoutSeconds: 1);

        Assert.Equal(AssistantFailure.AgentUnavailable, (await Assert.ThrowsAsync<AssistantFailedException>(() => AskAsync(refusing))).Reason);
        Assert.Equal(AssistantFailure.Timeout, (await Assert.ThrowsAsync<AssistantFailedException>(() => AskAsync(waiting))).Reason);
        Assert.Single(slow.Requests);
    }

    [Fact]
    public async Task Without_the_service_key_nothing_is_sent()
    {
        var handler = Answering(HttpStatusCode.OK, "{}");
        await using var provider = Build(handler, apiKey: null);

        Assert.Equal(AssistantFailure.AgentUnavailable, (await Assert.ThrowsAsync<AssistantFailedException>(() => AskAsync(provider))).Reason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task The_token_the_question_and_the_answer_appear_in_no_log_line_even_at_trace_level()
    {
        var token = $"sentinel-{Guid.NewGuid():N}";
        var logs = new CapturingProvider();
        await using var provider = Build(Answering(HttpStatusCode.OK, """{"answer":"ANSWER-MARKER-5e1a","sources":[],"turns":1,"costUsd":0.01}"""), logs);
        await AskAsync(provider, token);
        await using var failing = Build(Answering(HttpStatusCode.BadGateway, """{"code":"assistant.failed"}"""), logs);
        await Assert.ThrowsAsync<AssistantFailedException>(() => AskAsync(failing, token));

        var text = string.Join('\n', logs.Lines);
        Assert.Contains("assistant.failed", text, StringComparison.Ordinal);
        Assert.DoesNotContain(token, text, StringComparison.Ordinal);
        Assert.DoesNotContain(ServiceKey, text, StringComparison.Ordinal);
        Assert.DoesNotContain("ANSWER-MARKER-5e1a", text, StringComparison.Ordinal);
        Assert.DoesNotContain("What does Assessed mean", text, StringComparison.Ordinal);
    }
}
