using ClippyJobs.Hosting;
using ClippyJobs.Hosting.RateLimiting;
using ClippyJobs.IdentityProvider.Api;
using ClippyJobs.IdentityProvider.Infrastructure;

if (IdpCommands.TryRun(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting();
builder.Services.AddClientIpTokenBucketPolicies(builder.Configuration, [new RateLimitPolicy("Token", 10, 1, 30)]);
builder.Services.AddIdentityProviderInfrastructure(builder.Configuration);
builder.Services.AddIdpOpenIddict();

var app = builder.Build();

app.UseClippyJobsHosting();
app.UseRateLimiter();
app.UseAuthentication();

app.MapPost(OpenIddictSetup.TokenEndpointPath, TokenEndpoint.HandleAsync).RequireRateLimiting("Token");

app.Run();
