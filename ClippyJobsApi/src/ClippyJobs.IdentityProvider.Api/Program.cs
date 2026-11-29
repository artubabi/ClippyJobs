using ClippyJobs.Common;
using ClippyJobs.Common.RateLimiting;
using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.IdentityProvider.Api.Endpoints;
using ClippyJobs.IdentityProvider.Application;
using ClippyJobs.IdentityProvider.Infrastructure;

if (IdpCommands.TryRun(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting();
builder.Services.AddClientIpTokenBucketPolicies(builder.Configuration, [new RateLimitPolicy(TokenEndpoints.RateLimitPolicy, 10, 1, 30)]);
builder.Services.AddIdentityProviderApplication();
builder.Services.AddIdentityProviderInfrastructure(builder.Configuration);
builder.Services.AddIdpOpenIddict();

var app = builder.Build();

app.UseClippyJobsHosting();
app.UseRateLimiter();
app.UseAuthentication();

app.MapTokenEndpoints();

app.Run();
