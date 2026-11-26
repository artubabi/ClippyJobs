using ClippyJobs.Api;
using ClippyJobs.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddClippyJobsSerilog();
builder.Services.AddClippyJobsHosting(options => options.MapFriendlyExceptions());

var app = builder.Build();

app.UseClippyJobsHosting();

app.MapGet("/", () => "Hello there!");

app.Run();
