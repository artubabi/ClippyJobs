using ClippyJobs.Common.TokenExchange;
using ClippyJobs.McpServer.Api;
using ClippyJobs.McpServer.Api.Security;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Infrastructure.Api;
using ClippyJobs.McpServer.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ModelContextProtocol.Client;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ClippyJobs.McpServer.Tests;

/// <summary>The MCP server in a test host. The typed API client talks to a <see cref="FakeApi"/>, the token exchange to a <see cref="FakeIdp"/>, and every log event is captured.</summary>
public class McpServerFactory : WebApplicationFactory<AssemblyMarker>
{
    public const string ServiceKey = "test-service-key-0123456789abcdef-0123456789";

    public const string ClientSecret = "test-client-secret-0123456789abcdef-012345";

    public FakeApi Api { get; } = new();

    public FakeIdp Idp { get; } = new();

    public CapturingSink LogSink { get; } = new();

    protected virtual IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>();

    public HttpClient CreateHttpClient(string? serviceKey, string? token)
    {
        var client = CreateClient();
        if (serviceKey is not null)
        {
            client.DefaultRequestHeaders.Add(McpRequestGuard.ServiceKeyHeader, serviceKey);
        }

        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    public async Task<McpClient> ConnectAsync(string token, string serviceKey = ServiceKey)
    {
        var httpClient = CreateHttpClient(serviceKey, token);
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(httpClient.BaseAddress!, "mcp"), Name = "test" },
            httpClient,
            NullLoggerFactory.Instance,
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: CancellationToken.None);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Mcp:ServiceApiKey", ServiceKey);
        builder.UseSetting("Mcp:ApiBaseUrl", "http://api.test/");
        builder.UseSetting("Mcp:Authority", TestTokens.Issuer);
        builder.UseSetting("TokenExchange:ClientSecret", ClientSecret);
        builder.UseSetting("Serilog:WriteTo:1:Args:path", Path.Combine(Path.GetTempPath(), "clippyjobs-tests", "mcp-.log"));
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
                configuration.SigningKeys.Add(TestTokens.SigningKey);
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            });
            services.AddHttpClient<IRecruiterApi, ClippyJobsApiClient>().ConfigurePrimaryHttpMessageHandler(Api.CreateHandler);
            services.AddHttpClient<TokenExchangeClient>().ConfigurePrimaryHttpMessageHandler(Idp.CreateHandler);
            // Everything down to Trace (HTTP client headers included), except the SDK, which stays at the level of appsettings.json.
            // An own logger instance, not the static Log.Logger, so hosts of parallel tests never log into each other's sink.
            var logger = new LoggerConfiguration()
                .MinimumLevel.Verbose()
                .MinimumLevel.Override("ModelContextProtocol", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Sink(LogSink)
                .CreateLogger();
            services.AddSingleton<Serilog.ILogger>(logger);
            services.AddSerilog(logger, dispose: true);
        });
    }

    public sealed class CapturingSink : ILogEventSink
    {
        private readonly List<LogEvent> _events = [];

        public IReadOnlyList<LogEvent> Events
        {
            get
            {
                lock (_events)
                {
                    return [.. _events];
                }
            }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (_events)
            {
                _events.Add(logEvent);
            }
        }
    }
}
