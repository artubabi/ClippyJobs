using System.Net;
using System.Text;
using ClippyJobs.IdentityProvider.Api.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClippyJobs.IdentityProvider.Tests;

/// <summary>The two limits of the token endpoint (arc42 8.4.4) in a small host without the database: a strict one, and one for token exchange.</summary>
public class TokenRateLimitsTests
{
    private const string ExchangeForm = "grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Atoken-exchange&client_id=first";
    private const string PasswordForm = "grant_type=password&username=alice&password=wrong";

    private static async Task<IHost> StartAsync() =>
        await new HostBuilder().ConfigureWebHost(web => web
            .UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddRouting();
                services.AddTokenRateLimits(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:Token:TokenLimit"] = "1",
                    ["RateLimiting:Token:ReplenishmentPeriodSeconds"] = "3600",
                    ["RateLimiting:TokenExchange:TokenLimit"] = "3",
                    ["RateLimiting:TokenExchange:ReplenishmentPeriodSeconds"] = "3600",
                }).Build());
            })
            .Configure(app =>
            {
                app.UseRouting();
                app.UseTokenGrantDetection();
                app.UseRateLimiter();
                app.UseEndpoints(endpoints => endpoints
                    .MapPost("/connect/token", async context => await context.Response.WriteAsync((await context.Request.ReadFormAsync())["client_id"].ToString()))
                    .RequireRateLimiting(TokenEndpoints.RateLimitPolicy));
            })).StartAsync();

    private static async Task<List<HttpStatusCode>> PostAsync(IHost host, string form, int times, string contentType = "application/x-www-form-urlencoded")
    {
        using var client = host.GetTestClient();
        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var content = new StringContent(form, Encoding.UTF8, contentType);
            using var response = await client.PostAsync(new Uri("/connect/token", UriKind.Relative), content);
            statuses.Add(response.StatusCode);
        }

        return statuses;
    }

    [Fact]
    public async Task Exchanges_and_the_other_grants_use_separate_buckets()
    {
        using var host = await StartAsync();

        var passwords = await PostAsync(host, PasswordForm, 2);
        var exchanges = await PostAsync(host, ExchangeForm, 4);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.TooManyRequests], passwords);
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], exchanges);
    }

    [Fact]
    public async Task The_endpoint_still_reads_the_form_that_the_limiter_has_looked_at()
    {
        using var host = await StartAsync();
        using var client = host.GetTestClient();
        using var content = new StringContent(ExchangeForm, Encoding.UTF8, "application/x-www-form-urlencoded");

        using var response = await client.PostAsync(new Uri("/connect/token", UriKind.Relative), content);

        Assert.Equal("first", await response.Content.ReadAsStringAsync());
    }

    public static TheoryData<string> FormsThatOnlyLookLikeAnExchange() =>
    [
        $"{ExchangeForm}&grant_type=password",
        $"grant_type=password&{ExchangeForm}",
        $"{ExchangeForm}&padding={new string('x', 17 * 1024)}",
    ];

    [Theory]
    [MemberData(nameof(FormsThatOnlyLookLikeAnExchange))]
    public async Task A_repeated_grant_type_or_a_large_form_counts_against_the_strict_limit(string form)
    {
        using var host = await StartAsync();

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.TooManyRequests], await PostAsync(host, form, 2));
    }
}
