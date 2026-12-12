using ClippyJobs.Api;
using ClippyJobs.Api.Authentication;
using System.Text.Json.Serialization;
using ClippyJobs.Api.Endpoints;
using ClippyJobs.Core.Application;
using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Core.Infrastructure.Persistence;
using ClippyJobs.Common;
using ClippyJobs.Common.RateLimiting;
using ClippyJobs.SyntheticData;

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting(options => options.MapFriendlyExceptions());
builder.Services.AddClippyJobsApplication();
builder.Services.AddClippyJobsInfrastructure(builder.Configuration);
builder.Services.AddAuditPairSource();
builder.Services.Configure<ScreeningOptions>(builder.Configuration.GetSection("Screening"));
builder.Services.Configure<FairnessAuditOptions>(builder.Configuration.GetSection("FairnessAudit"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<ScreeningRunTimeoutService>();
builder.Services.AddHostedService<FairnessAuditHostedService>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddClippyJobsAuthentication(builder.Configuration);
builder.Services.AddClientIpTokenBucketPolicies(builder.Configuration, [new RateLimitPolicy(PublicEndpoints.SubmissionsRateLimitPolicy, 5, 1, 720)]);
builder.Services.AddRouteValueTokenBucketPolicies(builder.Configuration, AgentEndpoints.RunIdRouteValue, [new RateLimitPolicy(AgentEndpoints.RateLimitPolicy, 30, 2, 1)]);
builder.Services.AddAssistantRateLimit(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<ClippyJobsDbContext>();

var app = builder.Build();

app.UseClippyJobsHosting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseDelegatedTokenLogging();
app.UseAuthorization();

app.MapGet("/", () => "Hello there!").AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapMe();
app.MapJobPostings();
app.MapPipeline();
app.MapScreening();
app.MapShortlist();
app.MapFairness();
app.MapDashboard();
app.MapAssistant();
app.MapPublicEndpoints();
app.MapAgentEndpoints();

app.Run();
