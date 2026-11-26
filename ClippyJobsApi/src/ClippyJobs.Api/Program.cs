using ClippyJobs.Api;
using ClippyJobs.Api.Authentication;
using System.Text.Json.Serialization;
using ClippyJobs.Api.Endpoints;
using ClippyJobs.Core.Application;
using ClippyJobs.Core.Infrastructure;
using ClippyJobs.Core.Infrastructure.Persistence;
using ClippyJobs.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting(options => options.MapFriendlyExceptions());
builder.Services.AddClippyJobsApplication();
builder.Services.AddClippyJobsInfrastructure(builder.Configuration);
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddClippyJobsAuthentication(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<ClippyJobsDbContext>();

var app = builder.Build();

app.UseClippyJobsHosting();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "Hello there!").AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapMe();
app.MapJobPostings();

app.Run();
