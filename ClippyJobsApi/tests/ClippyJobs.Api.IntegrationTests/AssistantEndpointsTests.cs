using ClippyJobs.TestSupport;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Common.TokenExchange;
using ClippyJobs.Core.Domain.Assistant;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog.Events;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Task 30: <c>POST /assistant/chat</c> (arc42 5.2.12): validation, access, token exchange, error mapping, rate limit, log hygiene.</summary>
[Collection(ApiHostDefinition.Name)]
public class AssistantEndpointsTests(ClippyJobsApiFactory factory)
{
    private const string QuestionMarker = "QUESTION-MARKER-2f8a";

    private static object Question(string content = $"{QuestionMarker} How many applications wait?") =>
        new { messages = new[] { new { role = "user", content } }, language = "pl" };

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private static string Everything(LogEvent logEvent) =>
        string.Join('\n', [logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture), .. logEvent.Properties.Select(property => $"{property.Key}={property.Value}"), logEvent.Exception?.ToString() ?? string.Empty]);

    [Fact]
    public async Task A_recruiter_gets_the_answer_and_only_the_exchanged_token_reaches_the_agent_call()
    {
        var token = TestTokens.Create([PolicyNames.Recruiter], $"recruiter-{Guid.NewGuid():N}");
        using var recruiter = factory.CreateClient();
        recruiter.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var before = factory.Assistant.Calls.Count;

        using var response = await recruiter.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.StartsWith(FakeAssistantClient.AnswerMarker, body.GetProperty("answer").GetString(), StringComparison.Ordinal);
        var source = Assert.Single(body.GetProperty("sources").EnumerateArray());
        Assert.Equal(("page", "/recruiter/screening"), (source.GetProperty("kind").GetString(), source.GetProperty("target").GetString()));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("limit").ValueKind);
        Assert.Equal(["answer", "sources", "limit"], body.EnumerateObject().Select(property => property.Name));
        var call = Assert.Single(factory.Assistant.Calls.Skip(before));
        Assert.Equal(FakeTokenEndpoint.ExchangedToken, call.Token);
        var exchange = Assert.Single(factory.TokenEndpoint.Exchanges, form => form["subject_token"] == token);
        Assert.Equal(("clippyjobs-api", FakeTokenEndpoint.ClientSecret), (exchange["client_id"], exchange["client_secret"]));
        Assert.Equal(("clippyjobs-mcp", "mcp:read"), (exchange["audience"], exchange["scope"]));
        Assert.Equal("pl", call.Question.Language);
        Assert.DoesNotContain(token, await response.Content.ReadAsStringAsync(CancellationToken.None), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_identity_provider_that_gives_no_token_is_502_without_an_agent_call()
    {
        var failing = new FakeTokenEndpoint { Status = HttpStatusCode.InternalServerError };
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient<TokenExchangeClient>().ConfigurePrimaryHttpMessageHandler(failing.CreateHandler)));
        using var recruiter = host.CreateClient();
        recruiter.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.Create([PolicyNames.Recruiter]));
        var before = factory.Assistant.Calls.Count;

        using var response = await recruiter.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(AssistantErrorCodes.TokenExchangeFailed, (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Single(failing.Exchanges);
        Assert.Equal(before, factory.Assistant.Calls.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short-secret")]
    public void A_missing_or_short_exchange_secret_stops_the_api_at_start_up(string secret)
    {
        var exception = StartupFailure.Of(() =>
        {
            using var misconfigured = factory.WithWebHostBuilder(builder => builder.UseSetting("TokenExchange:ClientSecret", secret));
            using var client = misconfigured.CreateClient();
        });

        Assert.Contains("ClientSecret", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anonymous_callers_get_401_and_agent_tokens_get_403_without_an_agent_call()
    {
        var before = factory.Assistant.Calls.Count;
        using var anonymous = factory.CreateClient();
        using var agent = factory.CreateAuthenticatedClient([PolicyNames.Agent]);

        using var withoutToken = await anonymous.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);
        using var withAgentToken = await agent.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, withAgentToken.StatusCode);
        Assert.Equal(before, factory.Assistant.Calls.Count);
    }

    [Fact]
    public async Task An_invalid_request_is_422_with_the_fields()
    {
        using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
        var body = new
        {
            messages = new[] { new { role = "system", content = new string('x', 2001) } },
            language = "de",
        };

        using var response = await recruiter.PostAsJsonAsync("/assistant/chat", body, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal(AssistantErrorCodes.InvalidRequest, problem.GetProperty("code").GetString());
        var errors = problem.GetProperty("errors");
        Assert.Equal("invalid", errors.GetProperty("messages[0].role")[0].GetString());
        Assert.Equal("too_long", errors.GetProperty("messages[0].content")[0].GetString());
        Assert.Equal("last_must_be_user", errors.GetProperty("messages")[0].GetString());
        Assert.Equal("invalid", errors.GetProperty("language")[0].GetString());
    }

    [Theory]
    [InlineData(AgentStatus.NotConfigured)]
    [InlineData(AgentStatus.Unreachable)]
    public async Task An_agent_that_cannot_work_gives_502_agent_unavailable(AgentStatus status)
    {
        factory.Agent.Status = status;
        try
        {
            using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
            using var response = await recruiter.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);

            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
            Assert.Equal(AssistantErrorCodes.AgentUnavailable, (await ReadAsync(response)).GetProperty("code").GetString());
        }
        finally
        {
            factory.Agent.Status = AgentStatus.Ready;
        }
    }

    [Theory]
    [InlineData(AssistantFailure.AgentUnavailable, HttpStatusCode.BadGateway, AssistantErrorCodes.AgentUnavailable)]
    [InlineData(AssistantFailure.ToolsUnavailable, HttpStatusCode.BadGateway, AssistantErrorCodes.ToolsUnavailable)]
    [InlineData(AssistantFailure.AnswerWithheld, HttpStatusCode.BadGateway, AssistantErrorCodes.AnswerWithheld)]
    [InlineData(AssistantFailure.Timeout, HttpStatusCode.GatewayTimeout, AssistantErrorCodes.Timeout)]
    public async Task A_failure_of_the_agent_maps_to_its_status_and_code(AssistantFailure failure, HttpStatusCode status, string code)
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAssistantClient>();
            services.AddSingleton<IAssistantClient>(new FakeAssistantClient { Failure = failure });
        }));
        using var recruiter = host.CreateClient();
        recruiter.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.Create([PolicyNames.Recruiter]));

        using var response = await recruiter.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_rate_limit_is_a_bucket_per_recruiter_with_the_wait_in_retry_after()
    {
        using var limited = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Assistant:TokenLimit", "2");
            builder.UseSetting("RateLimiting:Assistant:ReplenishmentPeriodSeconds", "3600");
        });
        HttpClient ClientFor(string subject)
        {
            var client = limited.CreateClient();
            client.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.Create([PolicyNames.Recruiter], subject));
            return client;
        }

        using var first = ClientFor("recruiter-a");
        using var second = ClientFor("recruiter-b");
        using var anonymous = limited.CreateClient();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var _ = await anonymous.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);
        }

        var statuses = new List<HttpStatusCode>();
        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            last?.Dispose();
            last = await first.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);
            statuses.Add(last.StatusCode);
        }

        using var other = await second.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
        Assert.Equal("rate_limit.exceeded", (await ReadAsync(last!)).GetProperty("code").GetString());
        Assert.True(int.Parse(last!.Headers.RetryAfter!.ToString(), System.Globalization.CultureInfo.InvariantCulture) > 0);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        last.Dispose();
    }

    [Theory]
    [InlineData("120")]
    [InlineData("5")]
    public void A_wait_outside_the_time_out_chain_stops_the_api_at_start_up(string seconds)
    {
        var exception = StartupFailure.Of(() =>
        {
            using var misconfigured = factory.WithWebHostBuilder(builder => builder.UseSetting("Assistant:RequestTimeoutSeconds", seconds));
            using var client = misconfigured.CreateClient();
        });

        Assert.Contains("RequestTimeoutSeconds", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_question_creates_no_run_and_uses_no_screening_budget()
    {
        using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
        var budgetBefore = (await ReadAsync(await recruiter.GetAsync("/dashboard", CancellationToken.None))).GetProperty("budget").GetProperty("spentUsd").GetDecimal();
        var startedBefore = factory.Agent.Started.Count;

        using var response = await recruiter.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var budgetAfter = (await ReadAsync(await recruiter.GetAsync("/dashboard", CancellationToken.None))).GetProperty("budget").GetProperty("spentUsd").GetDecimal();
        Assert.Equal(budgetBefore, budgetAfter);
        Assert.Equal(startedBefore, factory.Agent.Started.Count);
    }

    [Fact]
    public async Task Neither_the_question_nor_the_answer_nor_the_token_is_logged_only_metadata()
    {
        var firstEvent = factory.LogSink.Events.Count;
        var token = TestTokens.Create([PolicyNames.Recruiter], $"recruiter-{Guid.NewGuid():N}");
        using var recruiter = factory.CreateClient();
        recruiter.DefaultRequestHeaders.Authorization = new("Bearer", token);

        using var response = await recruiter.PostAsJsonAsync("/assistant/chat", Question(), CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var events = factory.LogSink.Events.Skip(firstEvent).ToList();
        var text = string.Join('\n', events.Select(Everything));
        // Like LogHygieneTests, anchored on the request log of this host; the content of the service's own
        // metadata line is pinned by AssistantServiceTests.
        Assert.Contains(events, logEvent => Everything(logEvent).Contains("/assistant/chat", StringComparison.Ordinal));
        Assert.DoesNotContain(QuestionMarker, text, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeAssistantClient.AnswerMarker, text, StringComparison.Ordinal);
        Assert.DoesNotContain(token, text, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeTokenEndpoint.ExchangedToken, text, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeTokenEndpoint.ClientSecret, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer ", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("eyJ", text, StringComparison.Ordinal);
    }
}
