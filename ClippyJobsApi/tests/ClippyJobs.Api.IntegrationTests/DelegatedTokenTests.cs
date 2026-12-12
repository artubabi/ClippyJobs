using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Task 33, stage 2b: a token with <c>act</c> (issued by token exchange) is read-only and shows up in the log context (ADR-019).</summary>
public class DelegatedTokenUnitTests
{
    private static ClaimsPrincipal User(IReadOnlyList<Claim> claims) => new(new ClaimsIdentity(claims, "test"));

    private static async Task<bool> SucceedsAsync(ClaimsPrincipal user, object? resource)
    {
        var requirement = new ReadOnlyForDelegatedTokensRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, resource);
        await new ReadOnlyForDelegatedTokensHandler().HandleAsync(context);
        return context.HasSucceeded;
    }

    private static DefaultHttpContext Request(string method) => new() { Request = { Method = method } };

    [Theory]
    [InlineData("GET", true)]
    [InlineData("HEAD", true)]
    [InlineData("POST", false)]
    [InlineData("PUT", false)]
    [InlineData("PATCH", false)]
    [InlineData("DELETE", false)]
    [InlineData("OPTIONS", false)]
    public async Task A_delegated_token_passes_only_for_get_and_head(string method, bool allowed)
    {
        var user = User([new Claim("act", """{"sub":"clippyjobs-api"}""")]);

        Assert.Equal(allowed, await SucceedsAsync(user, Request(method)));
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("DELETE")]
    public async Task A_direct_token_is_not_limited(string method) =>
        Assert.True(await SucceedsAsync(User([new Claim("role", "Recruiter")]), Request(method)));

    [Fact]
    public async Task A_delegated_token_without_an_http_request_is_refused() =>
        Assert.False(await SucceedsAsync(User([new Claim("act", """{"sub":"x"}""")]), resource: null));

    [Theory]
    [InlineData("""{"sub":"clippyjobs-api"}""", "clippyjobs-api")]
    [InlineData("""{"sub":"clippyjobs-api","act":{"sub":"older"}}""", "clippyjobs-api")]
    [InlineData("not json", "unknown")]
    [InlineData("""{"other":1}""", "unknown")]
    [InlineData("""{"sub":5}""", "unknown")]
    [InlineData("""["x"]""", "unknown")]
    public void The_actor_is_read_from_the_act_claim(string claim, string expected) =>
        Assert.Equal(expected, DelegatedToken.ActorOf(User([new Claim("act", claim)])));

    [Fact]
    public async Task The_jwt_handler_exposes_the_act_object_as_an_act_claim()
    {
        var token = TestTokens.Create([PolicyNames.Recruiter], actor: "clippyjobs-api");

        var result = await new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler().ValidateTokenAsync(token, new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidIssuer = TestTokens.Issuer,
            ValidAudience = TestTokens.Audience,
            IssuerSigningKey = TestTokens.SigningKey,
            RoleClaimType = "role",
        });

        Assert.True(result.IsValid);
        var user = new ClaimsPrincipal(result.ClaimsIdentity);
        Assert.True(DelegatedToken.IsDelegated(user));
        Assert.Equal("clippyjobs-api", DelegatedToken.ActorOf(user));
        Assert.True(user.IsInRole("Recruiter"));
    }

    [Fact]
    public void A_shortened_actor_does_not_split_a_surrogate_pair()
    {
        var actor = DelegatedToken.ActorOf(User([new Claim("act", $$"""{"sub":"{{new string('a', 63)}}😀"}""")]))!;

        Assert.Equal(63, actor.Length);
    }

    [Fact]
    public async Task The_recruiter_and_agent_policies_and_the_fallback_policy_all_carry_the_requirement()
    {
        using var provider = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddLogging()
            .AddClippyJobsAuthentication(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build())
            .BuildServiceProvider();
        var policies = provider.GetRequiredService<IAuthorizationPolicyProvider>();

        var recruiter = await policies.GetPolicyAsync(PolicyNames.Recruiter);
        var agent = await policies.GetPolicyAsync(PolicyNames.Agent);
        var fallback = await policies.GetFallbackPolicyAsync();

        foreach (var policy in new[] { recruiter, agent, fallback })
        {
            Assert.Contains(policy!.Requirements, requirement => requirement is ReadOnlyForDelegatedTokensRequirement);
        }
    }

    [Fact]
    public void A_direct_token_has_no_actor()
    {
        var user = User([new Claim("sub", "someone")]);

        Assert.Null(DelegatedToken.ActorOf(user));
        Assert.False(DelegatedToken.IsDelegated(user));
    }

    [Fact]
    public void A_long_actor_is_shortened_for_the_log() =>
        Assert.Equal(64, DelegatedToken.ActorOf(User([new Claim("act", $$"""{"sub":"{{new string('a', 500)}}"}""")]))!.Length);
}

[Collection(ApiHostDefinition.Name)]
public class DelegatedTokenEndpointTests(ClippyJobsApiFactory factory)
{
    private HttpClient CreateClient(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task A_delegated_token_reads_but_gets_the_forbidden_code_for_a_write()
    {
        using var client = CreateClient(TestTokens.Create([PolicyNames.Recruiter], actor: "clippyjobs-api"));

        using var read = await client.GetAsync("/me", CancellationToken.None);
        using var write = await client.PostAsync($"/applications/{Guid.NewGuid()}/reject", JsonContentOf(new { reason = "x" }), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        using var body = await JsonDocument.ParseAsync(await write.Content.ReadAsStreamAsync(CancellationToken.None), cancellationToken: CancellationToken.None);
        Assert.Equal("auth.forbidden", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_direct_token_still_writes()
    {
        using var client = CreateClient(TestTokens.Create([PolicyNames.Recruiter]));

        using var write = await client.PostAsync($"/applications/{Guid.NewGuid()}/reject", JsonContentOf(new { reason = "x" }), CancellationToken.None);

        Assert.NotEqual(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.NotEqual(HttpStatusCode.Unauthorized, write.StatusCode);
    }

    [Fact]
    public async Task The_log_names_the_delegating_client_only_for_a_delegated_token()
    {
        using var delegated = CreateClient(TestTokens.Create([PolicyNames.Recruiter], actor: "clippyjobs-api"));
        using var direct = CreateClient(TestTokens.Create([PolicyNames.Recruiter]));

        var beforeDelegated = factory.LogSink.Events.Count;
        using var viaDelegated = await delegated.GetAsync("/me", CancellationToken.None);
        var beforeDirect = factory.LogSink.Events.Count;
        using var viaDirect = await direct.GetAsync("/me", CancellationToken.None);

        var delegatedEvents = factory.LogSink.Events.Skip(beforeDelegated).Take(beforeDirect - beforeDelegated).ToList();
        var directEvents = factory.LogSink.Events.Skip(beforeDirect).ToList();
        Assert.Contains(delegatedEvents, e => Property(e, "DelegatedBy") == "clippyjobs-api" && Property(e, "RequestPath") == "/me");
        Assert.DoesNotContain(directEvents, e => Property(e, "DelegatedBy") is not null);
    }

    private static string? Property(LogEvent logEvent, string name) =>
        logEvent.Properties.TryGetValue(name, out var value) ? ((ScalarValue)value).Value?.ToString() : null;

    private static StringContent JsonContentOf(object body) =>
        new(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
}
