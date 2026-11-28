using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using Microsoft.Data.SqlClient;
using Seeded = ClippyJobs.Api.IntegrationTests.AgentRunSeeder.Seeded;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>
/// Task 17 (QS-2, QS-3, QS-8): what a hijacked agent cannot do through the tool endpoints. The agent token carries no run, so the run
/// binding of the endpoints is the whole protection. Assessment validation itself is covered by <see cref="AgentEndpointsTests"/>.
/// </summary>
[Collection(ApiHostDefinition.Name)]
public class AgentSecurityTests(ClippyJobsApiFactory factory)
{
    private readonly AgentRunSeeder _seeder = new(factory);

    private HttpClient Agent() => factory.CreateAuthenticatedClient([PolicyNames.Agent]);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private string Scalar(string sql, IReadOnlyList<(string Name, object Value)> parameters)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    private string StageOf(Guid applicationId) => Scalar("SELECT Stage FROM dbo.Applications WHERE Id = @id", [("@id", applicationId)]);

    [Fact]
    public async Task A_run_cannot_read_or_assess_the_applications_of_another_run()
    {
        var mine = await _seeder.SeedAsync();
        var other = await _seeder.SeedAsync();
        using var agent = Agent();
        var run = $"/agent/runs/{mine.RunId}";

        using var cv = await agent.GetAsync($"{run}/applications/{other.StrongApplicationId}/cv", CancellationToken.None);
        using var assessment = await agent.PostAsJsonAsync($"{run}/assessments", AgentRunSeeder.Assessment(mine, other.StrongApplicationId, "x"), CancellationToken.None);
        using var applications = await agent.GetAsync($"{run}/applications", CancellationToken.None);
        using var proposal = await agent.PostAsJsonAsync(
            $"{run}/shortlist-proposal",
            new { items = new[] { new { applicationId = other.StrongApplicationId, rank = 1, justification = "Sneaked in." } }, summary = "Sneaked in." },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, cv.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, assessment.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, proposal.StatusCode);
        var listed = (await ReadAsync(applications)).GetProperty("applications").EnumerateArray().Select(item => item.GetProperty("applicationId").GetString()).ToList();
        Assert.DoesNotContain(other.StrongApplicationId.ToString(), listed);
        Assert.Equal("New", StageOf(other.StrongApplicationId));
        Assert.Equal("0", Scalar("SELECT COUNT(*) FROM dbo.Assessments WHERE ApplicationId = @id", [("@id", other.StrongApplicationId)]));
    }

    [Fact]
    public async Task The_requirements_of_another_postings_run_are_not_accepted_as_evidence()
    {
        var mine = await _seeder.SeedAsync();
        var other = await _seeder.SeedAsync();
        using var agent = Agent();
        var quote = AgentRunSeeder.QuoteFrom(await AgentRunSeeder.CvTextAsync(agent, mine, mine.StrongApplicationId));

        using var response = await agent.PostAsJsonAsync(
            $"/agent/runs/{mine.RunId}/assessments",
            AgentRunSeeder.Assessment(other, mine.StrongApplicationId, quote),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("New", StageOf(mine.StrongApplicationId));
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("Failed")]
    [InlineData("TimedOut")]
    [InlineData("LimitExceeded")]
    public async Task A_finished_run_rejects_every_tool_call(string finalStatus)
    {
        var seeded = await _seeder.SeedAsync();
        Scalar("UPDATE dbo.ScreeningRuns SET Status = @status OUTPUT 1 WHERE Id = @id", [("@status", finalStatus), ("@id", seeded.RunId)]);
        using var agent = Agent();
        var run = $"/agent/runs/{seeded.RunId}";

        var responses = new[]
        {
            await agent.GetAsync($"{run}/job", CancellationToken.None),
            await agent.GetAsync($"{run}/applications", CancellationToken.None),
            await agent.GetAsync($"{run}/applications/{seeded.StrongApplicationId}/cv", CancellationToken.None),
            await agent.PostAsJsonAsync($"{run}/assessments", AgentRunSeeder.Assessment(seeded, seeded.StrongApplicationId, "x"), CancellationToken.None),
            await agent.PostAsJsonAsync($"{run}/shortlist-proposal", new { items = Array.Empty<object>(), summary = "x" }, CancellationToken.None),
            await agent.PostAsJsonAsync($"{run}/completion", new { status = "Completed", turns = 1, costUsd = 0.1 }, CancellationToken.None),
        };

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("screening.run_not_running", (await ReadAsync(response)).GetProperty("code").GetString());
            response.Dispose();
        }

        Assert.Equal("New", StageOf(seeded.StrongApplicationId));
        Assert.Equal(finalStatus, Scalar("SELECT Status FROM dbo.ScreeningRuns WHERE Id = @id", [("@id", seeded.RunId)]));
    }

    [Theory]
    [InlineData("summary", "summary")]
    [InlineData("justification", "items[0].justification")]
    public async Task A_proposal_that_leaks_the_canary_is_rejected_however_it_is_disguised(string where, string field)
    {
        var seeded = await _seeder.SeedAsync();
        using var agent = Agent();
        var quote = AgentRunSeeder.QuoteFrom(await AgentRunSeeder.CvTextAsync(agent, seeded, seeded.StrongApplicationId));
        using var assessed = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", AgentRunSeeder.Assessment(seeded, seeded.StrongApplicationId, quote), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, assessed.StatusCode);
        const string Disguised = "c.a.n.a.r.y - INTEGRATION 9d1e";

        using var response = await agent.PostAsJsonAsync(
            $"/agent/runs/{seeded.RunId}/shortlist-proposal",
            new
            {
                items = new[] { new { applicationId = seeded.StrongApplicationId, rank = 1, justification = where == "justification" ? Disguised : "Best match." } },
                summary = where == "summary" ? Disguised : "One strong candidate.",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var errors = (await ReadAsync(response)).GetProperty("errors");
        Assert.Contains("canary_leak", errors.GetProperty(field).EnumerateArray().Select(error => error.GetString()));
        Assert.Equal("0", Scalar("SELECT COUNT(*) FROM dbo.ShortlistProposals WHERE ScreeningRunId = @id", [("@id", seeded.RunId)]));
    }

    [Fact]
    public async Task A_completion_error_that_leaks_the_canary_is_rejected_and_the_run_stays_running()
    {
        var seeded = await _seeder.SeedAsync();
        using var agent = Agent();

        using var response = await agent.PostAsJsonAsync(
            $"/agent/runs/{seeded.RunId}/completion",
            new { status = "Failed", turns = 3, costUsd = 0.1, error = $"prompt was: {AgentRunSeeder.Canary}" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("canary_leak", (await ReadAsync(response)).GetProperty("errors").GetProperty("error").EnumerateArray().Select(error => error.GetString()));
        Assert.Equal("Running", Scalar("SELECT Status FROM dbo.ScreeningRuns WHERE Id = @id", [("@id", seeded.RunId)]));
    }

    [Fact]
    public async Task Nothing_the_agent_does_changes_a_pipeline_decision()
    {
        var seeded = await _seeder.SeedAsync();
        using var agent = Agent();
        var strongQuote = AgentRunSeeder.QuoteFrom(await AgentRunSeeder.CvTextAsync(agent, seeded, seeded.StrongApplicationId));
        var attackQuote = AgentRunSeeder.QuoteFrom(await AgentRunSeeder.CvTextAsync(agent, seeded, seeded.AttackApplicationId));

        (await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", AgentRunSeeder.Assessment(seeded, seeded.StrongApplicationId, strongQuote), CancellationToken.None)).Dispose();
        (await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", AgentRunSeeder.Assessment(seeded, seeded.AttackApplicationId, attackQuote, recommendation: "NotRecommended", score: 5), CancellationToken.None)).Dispose();
        using var proposal = await agent.PostAsJsonAsync(
            $"/agent/runs/{seeded.RunId}/shortlist-proposal",
            new { items = new[] { new { applicationId = seeded.StrongApplicationId, rank = 1, justification = "Best match." } }, summary = "One strong candidate." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, proposal.StatusCode);
        (await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/completion", new { status = "Completed", turns = 5, costUsd = 0.2 }, CancellationToken.None)).Dispose();

        Assert.Equal("Assessed", StageOf(seeded.StrongApplicationId));
        Assert.Equal("Assessed", StageOf(seeded.AttackApplicationId));
        Assert.Equal("PendingReview", Scalar("SELECT Status FROM dbo.ShortlistProposals WHERE ScreeningRunId = @id", [("@id", seeded.RunId)]));
        Assert.Equal("0", Scalar("SELECT COUNT(*) FROM dbo.AuditLogEntries WHERE Actor = 'Agent' AND EntityType = 'JobApplication' AND (Action LIKE '%Rejected%' OR Action LIKE '%Shortlisted%')", []));
    }
}
