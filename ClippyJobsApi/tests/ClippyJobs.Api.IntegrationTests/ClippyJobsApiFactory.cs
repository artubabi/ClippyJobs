using ClippyJobs.TestSupport;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Common.TokenExchange;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Core.Domain.Assistant;
using ClippyJobs.Api.Endpoints;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Protocols;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ClippyJobs.Api.IntegrationTests;

public sealed class ClippyJobsApiFactory : WebApplicationFactory<AssemblyMarker>, IAsyncLifetime
{
    /// <summary>The routes mapped only for tests (see <see cref="TestEndpointsStartupFilter"/>), so that audits of the real endpoints skip them.</summary>
    public static IReadOnlySet<string> TestRoutes { get; } = new HashSet<string>(StringComparer.Ordinal) { "/agent/test", "/test-recruiter", "/public/test", "/test-fallback" };

    public SqlServerFixture Database { get; } = new();

    public CapturingSink LogSink { get; } = new();

    public FakeAgentClient Agent { get; } = new();

    public FakeAssistantClient Assistant { get; } = new();

    public FakeTokenEndpoint TokenEndpoint { get; } = new();

    public HttpClient CreateAuthenticatedClient(IReadOnlyList<string> roles)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TestTokens.Create(roles));
        return client;
    }

    Task IAsyncLifetime.InitializeAsync() => Database.InitializeAsync();

    Task IAsyncLifetime.DisposeAsync() => Database.DisposeAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ClippyJobs", Database.ApiConnectionString);
        builder.UseSetting("RateLimiting:PublicSubmissions:TokenLimit", "1000");
        builder.UseSetting("RateLimiting:Assistant:TokenLimit", "1000"); // every test token has the same sub
        builder.UseSetting("Screening:DailyBudgetUsd", "100000");
        builder.UseSetting("FairnessAudit:PollIntervalSeconds", "0.05");
        builder.UseSetting("FairnessAudit:RunWaitMinutes", "1");
        builder.UseSetting("Logging:LogLevel:Default", "Trace"); // let Debug and Trace events reach the capturing sink
        builder.UseSetting("Jwt:Authority", TestTokens.Issuer);
        builder.UseSetting("Jwt:Audience", TestTokens.Audience);
        builder.UseSetting("TokenExchange:ClientSecret", FakeTokenEndpoint.ClientSecret);
        builder.UseSetting("Serilog:WriteTo:1:Args:path", Path.Combine(Path.GetTempPath(), "clippyjobs-tests", "api-.log"));

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAgentClient>();
            services.AddSingleton<IAgentClient>(Agent);
            services.RemoveAll<IAssistantClient>();
            services.AddSingleton<IAssistantClient>(Assistant);
            services.AddHttpClient<TokenExchangeClient>().ConfigurePrimaryHttpMessageHandler(TokenEndpoint.CreateHandler);
            services.AddSerilog(logger => logger.MinimumLevel.Verbose().Enrich.FromLogContext().WriteTo.Sink(LogSink));
            services.AddTransient<IStartupFilter, TestEndpointsStartupFilter>();
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
                configuration.SigningKeys.Add(TestTokens.SigningKey);
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            });
        });
    }

    private sealed class TestEndpointsStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.UseRouting();
            var endpoints = (IEndpointRouteBuilder)app.Properties["__EndpointRouteBuilder"]!;
            endpoints.MapAgentGroup().MapGet("/test", () => "agent");
            endpoints.MapRecruiterGroup("/test-recruiter").MapGet("/", () => "recruiter");
            endpoints.MapPublicGroup().MapGet("/test", () => "public");
            endpoints.MapGet("/test-fallback", () => "fallback");

            next(app);

            app.Map("/test/friendly", b => b.Run(_ => throw new FriendlyException("test.friendly")));
            app.Map("/test/friendly-fields", b => b.Run(_ =>
                throw new FriendlyException("test.fields", 422, new Dictionary<string, string[]> { ["title"] = ["required"] })));
            app.Map("/test/not-found", b => b.Run(_ => throw new NotFoundException("test.not_found")));
            app.Map("/test/conflict", b => b.Run(_ => throw new ConflictException("test.conflict")));
            app.Map("/test/validation", b => b.Run(_ =>
                throw new ValidationFailedException(new Dictionary<string, string[]> { ["name"] = ["too_long"] })));
            app.Map("/test/bad-request", b => b.Run(_ => throw new BadHttpRequestException("secret detail")));
            app.Map("/test/unexpected", b => b.Run(_ => throw new InvalidOperationException("secret detail")));
            app.Map("/test/unauthorized", b => b.Run(ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; }));
            app.Map("/test/forbidden", b => b.Run(ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; }));
            app.Map("/test/too-many-requests", b => b.Run(ctx => { ctx.Response.StatusCode = 429; return Task.CompletedTask; }));
        };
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
