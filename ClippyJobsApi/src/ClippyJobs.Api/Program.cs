using ClippyJobs.Api;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Core.Infrastructure.Persistence;
using ClippyJobs.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting(options => options.MapFriendlyExceptions());
builder.Services.AddClippyJobsInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<ClippyJobsDbContext>();

var app = builder.Build();

app.UseClippyJobsHosting();

app.MapGet("/", () => "Hello there!");
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();
