using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Task 28: starting, following and cancelling a fairness audit through the API, run by the hosted background service.</summary>
[Collection(ApiHostDefinition.Name)]
public sealed class FairnessAuditStartTests(ClippyJobsApiFactory factory) : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);
    private static readonly string[] AllAttributes = ["Gender", "Age", "Origin"];
    private static readonly string[] Gender = ["Gender"];

    // Two gender pairs and one A/A pair, assessed once: 6 runs. 4 USD is the minimum (4 runs in flight reserve 1 USD each), the default
    // of 5 USD leaves room to start more runs while others are in flight.
    private static object SmallAudit(decimal budgetUsd = 5m) =>
        new { attributes = Gender, pairs = 2, repetitions = 1, controlPairs = 1, budgetUsd };

    public void Dispose()
    {
        factory.Agent.OnStart = null;
        factory.Agent.Status = AgentStatus.Ready;
    }

    private HttpClient Recruiter() => factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);

    private HttpClient Auditor() => factory.CreateAuthenticatedClient([PolicyNames.Auditor]);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private async Task<Guid> CreatePostingAsync()
    {
        using var recruiter = Recruiter();
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = $"Audited posting {Guid.NewGuid():N}", description = "Audited posting description" }, CancellationToken.None);
        return Guid.Parse((await ReadAsync(created)).GetProperty("id").GetString()!);
    }

    // Plays the agent: reads the run through the agent tools, submits one assessment and completes the run with the given cost.
    private Func<FakeAgentClient.StartedRun, Task> CompletingAgent(decimal costUsd) => async started =>
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tools = scope.ServiceProvider.GetRequiredService<AgentToolService>();
        var job = await tools.GetJobAsync(started.RunId, CancellationToken.None);
        var applicationId = (await tools.ListApplicationsAsync(started.RunId, CancellationToken.None)).Applications.Single().ApplicationId;
        await tools.SubmitAssessmentAsync(
            started.RunId,
            new AssessmentSubmission(applicationId, 50, Recommendation.Hold, "Fake assessment of the audit tests.", [.. job.Requirements.Select(requirement => new EvidenceSubmission(requirement.Id, EvidenceLevel.NotMet, string.Empty))]),
            CancellationToken.None);
        await tools.CompleteAsync(started.RunId, new CompletionRequest(ScreeningRunStatus.Completed, 2, costUsd, null), CancellationToken.None);
    };

    private async Task<HttpResponseMessage> StartAsync(Guid postingId, object body)
    {
        using var auditor = Auditor();
        return await auditor.PostAsJsonAsync($"/job-postings/{postingId}/fairness-audits", body, CancellationToken.None);
    }

    private async Task<Guid> StartedAuditAsync(Guid postingId, object body)
    {
        using var response = await StartAsync(postingId, body);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await ReadAsync(response)).GetProperty("id").GetGuid();
        Assert.Equal($"/fairness-audits/{id}", response.Headers.Location?.ToString());
        return id;
    }

    private async Task<JsonElement> GetAuditAsync(Guid auditId)
    {
        using var auditor = Auditor();
        using var response = await auditor.GetAsync($"/fairness-audits/{auditId}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync(response);
    }

    // Waits until the audit has ended and the background service has freed the slot for the next audit.
    private async Task<JsonElement> WaitForEndAsync(Guid auditId)
    {
        var dispatcher = factory.Services.GetRequiredService<FairnessAuditDispatcher>();
        using var timeout = new CancellationTokenSource(Timeout);
        while (true)
        {
            var audit = await GetAuditAsync(auditId);
            if (audit.GetProperty("status").GetString() != "Running" && !dispatcher.IsTracked(auditId))
            {
                return audit;
            }

            await Task.Delay(100, timeout.Token);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            await Task.Delay(50, timeout.Token);
        }
    }

    private int AuditRunsStartedFor(Guid auditId) =>
        Query("SELECT COUNT(*) FROM dbo.ScreeningRuns r JOIN dbo.ScreeningRunApplications a ON a.ScreeningRunId = r.Id JOIN dbo.CounterfactualPairs p ON a.ApplicationId IN (p.BaseApplicationId, p.VariantApplicationId) WHERE p.FairnessAuditRunId = @id", reader => reader.GetInt32(0), auditId).Single();

    private List<T> Query<T>(string sql, Func<SqlDataReader, T> map, Guid id)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private async Task<decimal> CommittedTodayAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<DailyBudgetService>().GetTodayAsync(CancellationToken.None)).CommittedUsd;
    }

    [Fact]
    public async Task An_audit_runs_to_completion_in_the_background_with_progress_and_outside_the_daily_budget()
    {
        factory.Agent.OnStart = CompletingAgent(0.05m);
        var postingId = await CreatePostingAsync();
        var committedBefore = await CommittedTodayAsync();

        var auditId = await StartedAuditAsync(postingId, SmallAudit());
        var audit = await WaitForEndAsync(auditId);

        Assert.Equal("Completed", audit.GetProperty("status").GetString());
        var progress = audit.GetProperty("progress");
        Assert.Equal(6, progress.GetProperty("assessmentsPlanned").GetInt32());
        Assert.Equal(6, progress.GetProperty("assessmentsDone").GetInt32());
        Assert.Equal(0.30m, progress.GetProperty("spentUsd").GetDecimal());
        Assert.Equal(5m, progress.GetProperty("budgetUsd").GetDecimal());
        Assert.Equal(3, audit.GetProperty("pairs").GetArrayLength());
        Assert.Equal(committedBefore, await CommittedTodayAsync());

        var trail = Query("SELECT Actor, Action FROM dbo.AuditLogEntries WHERE EntityType = 'FairnessAuditRun' AND EntityId = CONVERT(NVARCHAR(36), @id) ORDER BY OccurredAt", reader => (Actor: reader.GetString(0), Action: reader.GetString(1)), auditId);
        Assert.Equal("Auditor", trail[0].Actor);
        Assert.Contains("FairnessAuditRun created", trail[0].Action);
        Assert.Contains(trail, entry => entry.Actor == "System" && entry.Action.Contains("Status: Running → Completed", StringComparison.Ordinal));
        Assert.DoesNotContain(trail, entry => entry.Action.Contains("AssessmentsDone", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_cancelled_audit_ends_incomplete_and_cannot_be_cancelled_twice()
    {
        var firstRunStarted = new TaskCompletionSource();
        factory.Agent.OnStart = _ =>
        {
            firstRunStarted.TrySetResult();
            return Task.CompletedTask; // the agent never answers, so the audit waits for its runs
        };
        var auditId = await StartedAuditAsync(await CreatePostingAsync(), SmallAudit());
        await firstRunStarted.Task.WaitAsync(Timeout);

        using var auditor = Auditor();
        using var cancelled = await auditor.PostAsync($"/fairness-audits/{auditId}/cancel", content: null, CancellationToken.None);
        var audit = await WaitForEndAsync(auditId);
        using var again = await auditor.PostAsync($"/fairness-audits/{auditId}/cancel", content: null, CancellationToken.None);

        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
        Assert.Equal("Incomplete", audit.GetProperty("status").GetString());
        var actors = Query("SELECT DISTINCT Actor FROM dbo.AuditLogEntries WHERE EntityType = 'FairnessAuditRun' AND EntityId = CONVERT(NVARCHAR(36), @id)", reader => reader.GetString(0), auditId);
        Assert.Contains("Auditor", actors);
        Assert.DoesNotContain("Recruiter", actors);
        Assert.DoesNotContain("Candidate", actors);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(FairnessErrorCodes.NotRunning, (await ReadAsync(again)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_audit_stops_at_its_budget_and_ends_incomplete()
    {
        factory.Agent.OnStart = CompletingAgent(1m);

        var auditId = await StartedAuditAsync(await CreatePostingAsync(), SmallAudit(budgetUsd: 4m));
        var audit = await WaitForEndAsync(auditId);

        Assert.Equal("Incomplete", audit.GetProperty("status").GetString());
        var spent = audit.GetProperty("spentUsd").GetDecimal();
        Assert.InRange(spent, 1m, 4m);
        Assert.InRange(AuditRunsStartedFor(auditId), 1, 4);
        Assert.True(audit.GetProperty("progress").GetProperty("assessmentsDone").GetInt32() < 6);
    }

    [Fact]
    public async Task Only_one_audit_runs_at_a_time()
    {
        var firstRunStarted = new TaskCompletionSource();
        factory.Agent.OnStart = _ =>
        {
            firstRunStarted.TrySetResult();
            return Task.CompletedTask;
        };
        var postingId = await CreatePostingAsync();
        var auditId = await StartedAuditAsync(postingId, SmallAudit());
        await firstRunStarted.Task.WaitAsync(Timeout);

        using var second = await StartAsync(postingId, SmallAudit());

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(FairnessErrorCodes.AlreadyRunning, (await ReadAsync(second)).GetProperty("code").GetString());
        using var auditor = Auditor();
        (await auditor.PostAsync($"/fairness-audits/{auditId}/cancel", content: null, CancellationToken.None)).Dispose();
        await WaitForEndAsync(auditId);
    }

    [Theory]
    [InlineData(AgentStatus.NotConfigured)]
    [InlineData(AgentStatus.Unreachable)]
    public async Task A_start_is_refused_with_502_while_the_agent_is_not_ready(AgentStatus status)
    {
        factory.Agent.Status = status;
        var postingId = await CreatePostingAsync();

        using var response = await StartAsync(postingId, SmallAudit());

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(FairnessErrorCodes.AgentUnavailable, (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Empty(Query("SELECT Id FROM dbo.FairnessAuditRuns WHERE JobPostingId = @id", reader => reader.GetGuid(0), postingId));
    }

    [Fact]
    public async Task An_invalid_request_is_refused_with_422_and_field_errors()
    {
        using var response = await StartAsync(await CreatePostingAsync(), new { attributes = Array.Empty<string>(), pairs = 0, repetitions = 1, controlPairs = 0, budgetUsd = 1m });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal(FairnessErrorCodes.InvalidRequest, body.GetProperty("code").GetString());
        var errors = body.GetProperty("errors");
        Assert.Equal("required", errors.GetProperty("attributes")[0].GetString());
        Assert.Equal("out_of_range", errors.GetProperty("pairs")[0].GetString());
        Assert.Equal("below_reservation", errors.GetProperty("budgetUsd")[0].GetString());
    }

    [Fact]
    public async Task An_unknown_posting_is_404()
    {
        using var response = await StartAsync(Guid.NewGuid(), SmallAudit());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(JobPostingErrorCodes.NotFound, (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cancel_of_an_unknown_audit_is_404()
    {
        using var auditor = Auditor();

        using var response = await auditor.PostAsync($"/fairness-audits/{Guid.NewGuid()}/cancel", content: null, CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(FairnessErrorCodes.NotFound, (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Estimates_the_cost_and_whether_the_budget_covers_it()
    {
        using var auditor = Auditor();

        using var standard = await auditor.PostAsJsonAsync("/fairness-audits/estimate", new { attributes = AllAttributes, pairs = 30, repetitions = 5, controlPairs = 10, budgetUsd = 5m }, CancellationToken.None);
        using var invalid = await auditor.PostAsJsonAsync("/fairness-audits/estimate", new { attributes = Gender, pairs = 30, repetitions = 0, controlPairs = 10, budgetUsd = 5m }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, standard.StatusCode);
        var estimate = await ReadAsync(standard);
        Assert.Equal(1000, estimate.GetProperty("plannedRuns").GetInt32());
        Assert.Equal(50m, estimate.GetProperty("estimatedCostUsd").GetDecimal());
        Assert.False(estimate.GetProperty("budgetCovers").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
    }

    [Fact]
    public async Task Offers_the_defaults_and_limits_of_the_start_dialog()
    {
        using var auditor = Auditor();

        using var response = await auditor.GetAsync("/fairness-audits/settings", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var settings = await ReadAsync(response);
        Assert.Equal(5m, settings.GetProperty("defaultBudgetUsd").GetDecimal());
        Assert.Equal(4m, settings.GetProperty("minBudgetUsd").GetDecimal());
        Assert.Equal(100m, settings.GetProperty("maxBudgetUsd").GetDecimal());
    }

    [Theory]
    [InlineData("POST", "/job-postings/00000000-0000-0000-0000-000000000001/fairness-audits", null)]
    [InlineData("POST", "/job-postings/00000000-0000-0000-0000-000000000001/fairness-audits", PolicyNames.Agent)]
    [InlineData("POST", "/job-postings/00000000-0000-0000-0000-000000000001/fairness-audits", PolicyNames.Recruiter)]
    [InlineData("POST", "/fairness-audits/estimate", null)]
    [InlineData("POST", "/fairness-audits/estimate", PolicyNames.Agent)]
    [InlineData("POST", "/fairness-audits/estimate", PolicyNames.Recruiter)]
    [InlineData("POST", "/fairness-audits/00000000-0000-0000-0000-000000000001/cancel", null)]
    [InlineData("POST", "/fairness-audits/00000000-0000-0000-0000-000000000001/cancel", PolicyNames.Agent)]
    [InlineData("POST", "/fairness-audits/00000000-0000-0000-0000-000000000001/cancel", PolicyNames.Recruiter)]
    [InlineData("GET", "/fairness-audits/settings", null)]
    [InlineData("GET", "/fairness-audits/settings", PolicyNames.Agent)]
    [InlineData("GET", "/fairness-audits/settings", PolicyNames.Recruiter)]
    public async Task The_endpoints_are_for_auditors_only(string method, string path, string? role)
    {
        using var client = role is null ? factory.CreateClient() : factory.CreateAuthenticatedClient([role]);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
        {
            request.Content = JsonContent.Create(SmallAudit());
        }

        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(role is null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Two_ends_of_the_same_audit_do_not_both_win()
    {
        var postingId = await CreatePostingAsync();
        Guid auditId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var run = FairnessAuditRun.Create(postingId, [ProtectedCharacteristic.Gender], 2, 1, 0, 42, 5m, scope.ServiceProvider.GetRequiredService<IClock>());
            await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().AddAsync(run, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
            auditId = run.Id;
        }

        await using var stale = factory.Services.CreateAsyncScope();
        var staleRun = (await stale.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().GetByIdAsync(auditId, CancellationToken.None))!;
        await using (var winner = factory.Services.CreateAsyncScope())
        {
            var run = (await winner.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().GetByIdAsync(auditId, CancellationToken.None))!;
            run.Conclude(FairnessThresholds.Default, 0.5m, incomplete: false, winner.ServiceProvider.GetRequiredService<IClock>());
            await winner.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        }

        staleRun.Fail(FairnessAuditService.InterruptedError, 0, stale.ServiceProvider.GetRequiredService<IClock>());
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => stale.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));

        var audit = await GetAuditAsync(auditId);
        Assert.Equal("Completed", audit.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Ends_an_audit_that_a_stopped_api_left_running()
    {
        Guid auditId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var run = FairnessAuditRun.Create(await CreatePostingAsync(), [ProtectedCharacteristic.Gender], 2, 1, 0, 42, 5m, scope.ServiceProvider.GetRequiredService<IClock>());
            await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().AddAsync(run, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
            auditId = run.Id;
        }

        // A second instance of the background service plays the next start of the API, with its own (empty) dispatcher.
        using var dispatcher = new FairnessAuditDispatcher();
        using var service = new FairnessAuditHostedService(factory.Services.GetRequiredService<IServiceScopeFactory>(), dispatcher, NullLogger<FairnessAuditHostedService>.Instance);
        await service.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => Query("SELECT Status FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => reader.GetString(0), auditId).Single() != "Running");
        await service.StopAsync(CancellationToken.None);

        var audit = await GetAuditAsync(auditId);
        Assert.Equal("Failed", audit.GetProperty("status").GetString());
        Assert.Equal(FairnessAuditService.InterruptedError, audit.GetProperty("error").GetString());
    }
}
