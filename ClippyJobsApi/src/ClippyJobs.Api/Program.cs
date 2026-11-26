using ClippyJobs.Api;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Api.Endpoints;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Core.Infrastructure.Persistence;
using ClippyJobs.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting(options => options.MapFriendlyExceptions());
builder.Services.AddClippyJobsInfrastructure(builder.Configuration);
builder.Services.AddClippyJobsAuthentication(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<ClippyJobsDbContext>();

var app = builder.Build();

app.UseClippyJobsHosting();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "Hello there!").AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapMe();

app.Run();
