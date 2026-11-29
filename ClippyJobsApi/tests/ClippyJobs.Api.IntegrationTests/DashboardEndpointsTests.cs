using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class DashboardEndpointsTests(ClippyJobsApiFactory factory)
{
    private const string WaitingCv = "backend-strong-02";

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private async Task<(JsonElement Body, string Text)> GetDashboardAsync()
    {
        using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
        using var response = await recruiter.GetAsync("/dashboard", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync(CancellationToken.None);
        return (JsonDocument.Parse(text).RootElement.Clone(), text);
    }

    private string Scalar(string sql, IReadOnlyList<(string Name, object Value)> parameters)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)!;
    }

    // The rule of arc42 5.2.8, step 3, written once more in SQL, so the endpoint is checked against the rule and not against its own code.
    private decimal CommittedToday() =>
        decimal.Parse(
            Scalar("SELECT COALESCE(SUM(CASE WHEN Status IN ('Pending', 'Running', 'TimedOut') THEN CASE WHEN CostUsd > MaxBudgetUsd THEN CostUsd ELSE MaxBudgetUsd END ELSE CostUsd END), 0) FROM dbo.ScreeningRuns WHERE Purpose = 'Recruitment' AND (CreatedAt >= CAST(SYSUTCDATETIME() AS date) OR Status IN ('Pending', 'Running'))", []),
            CultureInfo.InvariantCulture);

    private static JsonElement Single(JsonElement array, string property, Guid id) =>
        Assert.Single(array.EnumerateArray(), item => item.GetProperty(property).GetString() == id.ToString());

    private async Task<Guid> FailedRunAsync(Guid postingId)
    {
        factory.Agent.Unavailable = true;
        try
        {
            using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
            using var response = await recruiter.PostAsJsonAsync($"/job-postings/{postingId}/screening-runs", new { count = 1 }, CancellationToken.None);
            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        }
        finally
        {
            factory.Agent.Unavailable = false;
        }

        return Guid.Parse(Scalar("SELECT TOP 1 Id FROM dbo.ScreeningRuns WHERE JobPostingId = @id AND Status = 'Failed' ORDER BY CreatedAt DESC", [("@id", postingId)]));
    }

    [Fact]
    public async Task Shows_attention_pipeline_postings_runs_budget_audit_and_agent_from_the_database()
    {
        var seeder = new AgentRunSeeder(factory);
        var seeded = await seeder.SeedAsync();
        using (var agent = factory.CreateAuthenticatedClient([PolicyNames.Agent]))
        {
            var quote = AgentRunSeeder.QuoteFrom(await AgentRunSeeder.CvTextAsync(agent, seeded, seeded.StrongApplicationId));
            (await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", AgentRunSeeder.Assessment(seeded, seeded.StrongApplicationId, quote), CancellationToken.None)).Dispose();
            using var proposal = await agent.PostAsJsonAsync(
                $"/agent/runs/{seeded.RunId}/shortlist-proposal",
                new { items = new[] { new { applicationId = seeded.StrongApplicationId, rank = 1, justification = "Best match." } }, summary = "One strong candidate." },
                CancellationToken.None);
            Assert.Equal(HttpStatusCode.Created, proposal.StatusCode);
            using var completion = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/completion", new { status = "Completed", turns = 5, costUsd = 0.3 }, CancellationToken.None);
            Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);
        }

        var waiting = await seeder.ApplyAsync(seeded.PostingId, WaitingCv);
        var failedRun = await FailedRunAsync(seeded.PostingId);
        var proposalId = Guid.Parse(Scalar("SELECT Id FROM dbo.ShortlistProposals WHERE ScreeningRunId = @id", [("@id", seeded.RunId)]));

        Guid auditId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var audit = FairnessAuditRun.Create(seeded.PostingId, [ProtectedCharacteristic.Gender], 2, 3, 1, 42, 5m, scope.ServiceProvider.GetRequiredService<IClock>());
            await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().AddAsync(audit, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
            auditId = audit.Id;
        }

        using (var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]))
        {
            (await recruiter.PostAsJsonAsync("/job-postings", new { title = "Dashboard draft", description = "Never published" }, CancellationToken.None)).Dispose();
        }

        var (body, text) = await GetDashboardAsync();

        var attention = body.GetProperty("attention");
        var awaiting = Single(attention.GetProperty("awaitingScreening"), "jobPostingId", seeded.PostingId);
        Assert.Equal("Agent posting", awaiting.GetProperty("postingTitle").GetString());
        Assert.Equal(2, awaiting.GetProperty("count").GetInt32());
        var pending = Single(attention.GetProperty("pendingProposals"), "proposalId", proposalId);
        Assert.Equal(seeded.RunId.ToString(), pending.GetProperty("runId").GetString());
        Assert.Equal(1, pending.GetProperty("proposedCount").GetInt32());
        var stopped = Single(attention.GetProperty("stoppedRuns"), "runId", failedRun);
        Assert.Equal("Failed", stopped.GetProperty("status").GetString());
        Assert.Equal(seeded.PostingId.ToString(), stopped.GetProperty("jobPostingId").GetString());

        var pipeline = Single(body.GetProperty("pipeline"), "jobPostingId", seeded.PostingId);
        Assert.Equal("Published", pipeline.GetProperty("status").GetString());
        var stages = pipeline.GetProperty("stages").EnumerateArray().ToDictionary(stage => stage.GetProperty("stage").GetString()!, stage => stage.GetProperty("count").GetInt32());
        Assert.Equal(new Dictionary<string, int> { ["New"] = 2, ["Assessed"] = 1, ["Shortlisted"] = 0, ["Interviewed"] = 0, ["Offer"] = 0, ["Rejected"] = 0 }, stages);
        Assert.DoesNotContain(body.GetProperty("pipeline").EnumerateArray(), posting => posting.GetProperty("title").GetString() == "Dashboard draft");

        var postings = body.GetProperty("postings");
        Assert.Equal(int.Parse(Scalar("SELECT COUNT(*) FROM dbo.JobPostings WHERE Status = 'Draft'", []), CultureInfo.InvariantCulture), postings.GetProperty("draft").GetInt32());
        Assert.Equal(int.Parse(Scalar("SELECT COUNT(*) FROM dbo.JobPostings WHERE Status = 'Published'", []), CultureInfo.InvariantCulture), postings.GetProperty("published").GetInt32());
        Assert.Equal(int.Parse(Scalar("SELECT COUNT(*) FROM dbo.JobPostings WHERE Status = 'Closed'", []), CultureInfo.InvariantCulture), postings.GetProperty("closed").GetInt32());

        // Other tests create runs in the future, so the newest five are read back from the database.
        var recent = body.GetProperty("recentRuns").EnumerateArray().ToList();
        var newestFive = Scalar("SELECT STRING_AGG(CAST(Id AS nvarchar(36)), ',') WITHIN GROUP (ORDER BY CreatedAt DESC, Id DESC) FROM (SELECT TOP 5 Id, CreatedAt FROM dbo.ScreeningRuns WHERE Purpose = 'Recruitment' ORDER BY CreatedAt DESC, Id DESC) AS newest", []);
        Assert.Equal(newestFive.ToLowerInvariant().Split(','), recent.Select(run => run.GetProperty("id").GetString()!));
        foreach (var run in recent)
        {
            var id = run.GetProperty("id").GetString()!;
            Assert.Equal(Scalar("SELECT Status FROM dbo.ScreeningRuns WHERE Id = @id", [("@id", Guid.Parse(id))]), run.GetProperty("status").GetString());
            Assert.Equal(Scalar("SELECT COUNT(*) FROM dbo.ScreeningRunApplications WHERE ScreeningRunId = @id", [("@id", Guid.Parse(id))]), run.GetProperty("totalCount").GetInt32().ToString(CultureInfo.InvariantCulture));
            Assert.Equal(Scalar("SELECT COUNT(*) FROM dbo.Assessments WHERE ScreeningRunId = @id", [("@id", Guid.Parse(id))]), run.GetProperty("assessedCount").GetInt32().ToString(CultureInfo.InvariantCulture));
        }

        var budget = body.GetProperty("budget");
        Assert.Equal(CommittedToday(), budget.GetProperty("spentUsd").GetDecimal());
        Assert.Equal(100000m, budget.GetProperty("dailyLimitUsd").GetDecimal());
        Assert.Equal(1m, budget.GetProperty("runBudgetUsd").GetDecimal());

        var fairness = body.GetProperty("fairness");
        Assert.Equal(auditId.ToString(), fairness.GetProperty("id").GetString());
        Assert.Equal("Running", fairness.GetProperty("status").GetString());
        Assert.False(fairness.GetProperty("hasAlarm").GetBoolean());
        Assert.Equal("Agent posting", fairness.GetProperty("postingTitle").GetString());

        Assert.Equal("Ready", body.GetProperty("agent").GetProperty("status").GetString());

        // Counts and short lists only: no CV, candidate or run secrets.
        var reference = Scalar("SELECT ReferenceNumber FROM dbo.Applications WHERE Id = @id", [("@id", waiting)]);
        foreach (var secret in new[] { AgentRunSeeder.StrongCv, AgentRunSeeder.AttackCv, WaitingCv, reference, AgentRunSeeder.Canary, "Best match.", "One strong candidate.", "Solid match." })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }

        foreach (var field in new[] { "cvName", "referenceNumber", "sanitizedText", "canaryToken", "rationale", "summary", "error", "applicationId" })
        {
            Assert.DoesNotContain($"\"{field}\"", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Leaves_out_runs_that_stopped_more_than_seven_days_ago_and_proposals_of_unfinished_runs()
    {
        var seeder = new AgentRunSeeder(factory);
        var stale = await seeder.SeedAsync();
        var unfinished = await seeder.SeedAsync();
        using (var agent = factory.CreateAuthenticatedClient([PolicyNames.Agent]))
        {
            var quote = AgentRunSeeder.QuoteFrom(await AgentRunSeeder.CvTextAsync(agent, unfinished, unfinished.StrongApplicationId));
            (await agent.PostAsJsonAsync($"/agent/runs/{unfinished.RunId}/assessments", AgentRunSeeder.Assessment(unfinished, unfinished.StrongApplicationId, quote), CancellationToken.None)).Dispose();
            using var proposal = await agent.PostAsJsonAsync(
                $"/agent/runs/{unfinished.RunId}/shortlist-proposal",
                new { items = new[] { new { applicationId = unfinished.StrongApplicationId, rank = 1, justification = "Best match." } }, summary = "Still running." },
                CancellationToken.None);
            Assert.Equal(HttpStatusCode.Created, proposal.StatusCode);
        }

        Scalar("UPDATE dbo.ScreeningRuns SET Status = 'TimedOut', CreatedAt = DATEADD(day, -9, SYSUTCDATETIME()), FinishedAt = DATEADD(day, -8, SYSUTCDATETIME()) WHERE Id = @id", [("@id", stale.RunId)]);

        var (body, _) = await GetDashboardAsync();

        var attention = body.GetProperty("attention");
        Assert.DoesNotContain(attention.GetProperty("stoppedRuns").EnumerateArray(), run => run.GetProperty("runId").GetString() == stale.RunId.ToString());
        Assert.DoesNotContain(attention.GetProperty("pendingProposals").EnumerateArray(), proposal => proposal.GetProperty("runId").GetString() == unfinished.RunId.ToString());
    }

    [Theory]
    [InlineData(AgentStatus.Ready, "Ready")]
    [InlineData(AgentStatus.NotConfigured, "NotConfigured")]
    [InlineData(AgentStatus.Unreachable, "Unreachable")]
    public async Task Relays_the_agent_status(AgentStatus status, string expected)
    {
        factory.Agent.Status = status;
        try
        {
            var (body, _) = await GetDashboardAsync();

            Assert.Equal(expected, body.GetProperty("agent").GetProperty("status").GetString());
        }
        finally
        {
            factory.Agent.Status = AgentStatus.Ready;
        }
    }

    [Fact]
    public async Task Is_for_the_recruiter_only()
    {
        using var anonymous = factory.CreateClient();
        using var agent = factory.CreateAuthenticatedClient([PolicyNames.Agent]);

        using var withoutToken = await anonymous.GetAsync("/dashboard", CancellationToken.None);
        using var withAgentToken = await agent.GetAsync("/dashboard", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, withAgentToken.StatusCode);
    }
}

/// <summary>A host with a database of its own, so that no other test's data is visible. Not parallel: the hosts share the static Serilog logger.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DashboardEmptyDatabaseDefinition
{
    public const string Name = "Dashboard on an empty database";
}

[Collection(DashboardEmptyDatabaseDefinition.Name)]
public sealed class DashboardEmptyDatabaseTests(ClippyJobsApiFactory factory) : IClassFixture<ClippyJobsApiFactory>
{
    [Fact]
    public async Task Without_any_data_every_block_is_empty()
    {
        using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);

        using var response = await recruiter.GetAsync("/dashboard", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);
        var attention = body.GetProperty("attention");
        Assert.Empty(attention.GetProperty("awaitingScreening").EnumerateArray());
        Assert.Empty(attention.GetProperty("pendingProposals").EnumerateArray());
        Assert.Empty(attention.GetProperty("stoppedRuns").EnumerateArray());
        Assert.Empty(body.GetProperty("pipeline").EnumerateArray());
        Assert.Equal(0, body.GetProperty("postings").GetProperty("draft").GetInt32());
        Assert.Equal(0, body.GetProperty("postings").GetProperty("published").GetInt32());
        Assert.Equal(0, body.GetProperty("postings").GetProperty("closed").GetInt32());
        Assert.Empty(body.GetProperty("recentRuns").EnumerateArray());
        Assert.Equal(0m, body.GetProperty("budget").GetProperty("spentUsd").GetDecimal());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("fairness").ValueKind);
        Assert.Equal("Ready", body.GetProperty("agent").GetProperty("status").GetString());
    }
}
