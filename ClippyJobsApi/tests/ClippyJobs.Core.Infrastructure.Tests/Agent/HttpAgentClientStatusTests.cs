using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ClippyJobs.Common.Correlation;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Core.Infrastructure.Agent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.Core.Infrastructure.Tests.Agent;

/// <summary>The status relay through the production registration, against fake agents on real sockets.</summary>
public sealed class HttpAgentClientStatusTests : IDisposable
{
    private const string ServiceKey = "service-key-service-key-service-key";

    private readonly CapturingLoggerProvider _logs = new();
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }
    }

    private sealed class NoCorrelation : ICorrelationIdAccessor
    {
        public string? CorrelationId => "corr-1";
    }

    private sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

    private sealed class CapturingLoggerProvider : ILoggerProvider, ILogger
    {
        private readonly List<LogEntry> _entries = [];

        public IReadOnlyList<LogEntry> Entries
        {
            get
            {
                lock (_entries)
                {
                    return [.. _entries];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_entries)
            {
                _entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
            }
        }

        public void Dispose()
        {
        }
    }

    /// <summary>A fake agent that answers every connection with the same raw HTTP response, or never answers when the response is null.</summary>
    private sealed class FakeAgent : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly List<string> _requests = [];

        public FakeAgent(string? response)
        {
            _listener.Start();
            _ = ServeAsync(response);
        }

        public string BaseUrl => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public IReadOnlyList<string> Requests
        {
            get
            {
                lock (_requests)
                {
                    return [.. _requests];
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }

        private async Task ServeAsync(string? response)
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var socket = await _listener.AcceptTcpClientAsync(_stop.Token);
                    _ = AnswerAsync(socket, response);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
            }
        }

        private async Task AnswerAsync(TcpClient socket, string? response)
        {
            using (socket)
            {
                var stream = socket.GetStream();
                var buffer = new byte[4096];
                var read = await stream.ReadAsync(buffer, _stop.Token);
                lock (_requests)
                {
                    _requests.Add(Encoding.ASCII.GetString(buffer, 0, read));
                }

                if (response is null)
                {
                    await Task.Delay(Timeout.Infinite, _stop.Token).ContinueWith(_ => { }, TaskScheduler.Default);
                    return;
                }

                await stream.WriteAsync(Encoding.ASCII.GetBytes(response), _stop.Token);
            }
        }
    }

    private static string Http(int status, string body) =>
        $"HTTP/1.1 {status} X\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";

    /// <summary>
    /// The tests that expect an answer replace the time-out of 2 s, which a fake agent can miss on a busy CI runner. Only the test of the
    /// time-out itself keeps the one of the production registration.
    /// </summary>
    private IAgentClient Client(string? baseUrl, string? apiKey = ServiceKey, bool productionTimeout = false)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(_logs));
        services.AddSingleton<ICorrelationIdAccessor, NoCorrelation>();
        services.Configure<AgentServiceOptions>(options =>
        {
            options.BaseUrl = baseUrl;
            options.ApiKey = apiKey;
        });
        services.AddAgentClient();
        if (!productionTimeout)
        {
            services.AddHttpClient(HttpAgentClient.StatusClientName).ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(30));
        }

        var provider = services.BuildServiceProvider();
        _disposables.Add(provider);
        return provider.GetRequiredService<IAgentClient>();
    }

    private FakeAgent Agent(string? response)
    {
        var agent = new FakeAgent(response);
        _disposables.Add(agent);
        return agent;
    }

    private static string ClosedPortUrl()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return $"http://127.0.0.1:{port}";
    }

    [Theory]
    [InlineData("""{"status":"ok","model":"configured"}""", AgentStatus.Ready)]
    [InlineData("""{"status":"ok","model":"unconfigured"}""", AgentStatus.NotConfigured)]
    public async Task Relays_the_answer_of_the_agent(string body, AgentStatus expected)
    {
        var agent = Agent(Http(200, body));

        var status = await Client(agent.BaseUrl).GetStatusAsync(CancellationToken.None);

        Assert.Equal(expected, status);
        Assert.DoesNotContain(_logs.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Calls_the_anonymous_health_endpoint_without_the_service_key_or_a_token()
    {
        var agent = Agent(Http(200, """{"status":"ok","model":"configured"}"""));

        await Client(agent.BaseUrl).GetStatusAsync(CancellationToken.None);

        var request = Assert.Single(agent.Requests);
        Assert.StartsWith("GET /health HTTP/1.1", request, StringComparison.Ordinal);
        Assert.DoesNotContain(HttpAgentClient.ServiceKeyHeader, request, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Authorization", request, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ServiceKey, request, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_agent_that_refuses_the_connection_is_unreachable_and_logged_as_a_warning_without_a_stack_trace()
    {
        var status = await Client(ClosedPortUrl()).GetStatusAsync(CancellationToken.None);

        Assert.Equal(AgentStatus.Unreachable, status);
        var warning = Assert.Single(_logs.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Null(warning.Exception);
        Assert.Contains("HttpRequestException", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_agent_that_does_not_answer_is_unreachable_after_about_two_seconds_without_a_retry()
    {
        var agent = Agent(null);
        var stopwatch = Stopwatch.StartNew();

        var status = await Client(agent.BaseUrl, productionTimeout: true).GetStatusAsync(CancellationToken.None);

        stopwatch.Stop();
        Assert.Equal(AgentStatus.Unreachable, status);
        // The lower bound shows the time-out fired (not a refusal). The upper bound is loose for a busy CI runner and still
        // rules out the resilience pipeline of the run client (30 s with retries); the single request shows there is no retry.
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(1.9), $"answered after {stopwatch.Elapsed}, before the time-out");
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"answered after {stopwatch.Elapsed}");
        Assert.Single(agent.Requests);
        Assert.Single(_logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Exception is null);
    }

    [Theory]
    [InlineData(500, """{"status":"ok","model":"configured"}""")]
    [InlineData(200, "not json")]
    public async Task An_unexpected_answer_is_unreachable(int code, string body)
    {
        var agent = Agent(Http(code, body));

        var status = await Client(agent.BaseUrl).GetStatusAsync(CancellationToken.None);

        Assert.Equal(AgentStatus.Unreachable, status);
        Assert.Single(agent.Requests);
        Assert.Single(_logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Exception is null);
    }

    [Fact]
    public async Task An_oversized_answer_is_unreachable()
    {
        var agent = Agent(Http(200, $$"""{"status":"ok","model":"configured","padding":"{{new string('x', 10_000)}}"}"""));

        Assert.Equal(AgentStatus.Unreachable, await Client(agent.BaseUrl).GetStatusAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(null, ServiceKey)]
    [InlineData("", ServiceKey)]
    [InlineData("http://agent:8080", null)]
    [InlineData("http://agent:8080", " ")]
    public async Task Without_the_agent_address_or_service_key_the_api_cannot_start_runs_so_the_agent_is_not_configured(string? baseUrl, string? apiKey)
    {
        Assert.Equal(AgentStatus.NotConfigured, await Client(baseUrl, apiKey).GetStatusAsync(CancellationToken.None));
    }
}
