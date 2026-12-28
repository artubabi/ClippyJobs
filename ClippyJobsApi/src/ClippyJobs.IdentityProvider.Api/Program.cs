using ClippyJobs.Common;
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
builder.Services.AddTokenRateLimits(builder.Configuration);
builder.Services.AddIdentityProviderApplication();
builder.Services.AddIdentityProviderInfrastructure(builder.Configuration);
builder.Services.AddIdpOpenIddict();
builder.Services.AddIdpSession(builder.Configuration);

var app = builder.Build();

app.UseClippyJobsHosting();
app.UseTokenGrantDetection();
app.UseRateLimiter();
app.UseAuthentication();

app.MapAuthorizationEndpoints();
app.MapAccountEndpoints();
app.MapTokenEndpoints();

app.Run();
