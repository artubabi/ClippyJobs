using ClippyJobs.Common;
using ClippyJobs.McpServer.Api;
using ClippyJobs.McpServer.Api.Security;
using ClippyJobs.McpServer.Infrastructure;

if (args is [HealthProbe.Command])
{
    return await HealthProbe.RunAsync();
}

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting();
builder.Services.AddMcpServerInfrastructure(builder.Configuration);
builder.Services.AddMcpAuthentication(builder.Configuration);
builder.Services.AddMcpEndpoint(builder.Configuration);

var app = builder.Build();

app.UseClippyJobsHosting();
app.UseMiddleware<McpRequestGuard>();
app.UseRateLimiter();
app.UseRequestTimeouts();

app.MapClippyJobsMcp();

await app.RunAsync();
return 0;
