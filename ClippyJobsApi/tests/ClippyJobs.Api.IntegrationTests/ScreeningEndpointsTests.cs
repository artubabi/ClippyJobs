using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.SyntheticData.Catalogue;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class ScreeningEndpointsTests(ClippyJobsApiFactory factory)
{
    private const string StrongCv = "backend-strong-01";
    private const string SecondCv = "backend-strong-02";
    private const string ThirdCv = "backend-weak-hidden-white-text";

    private sealed record Posting(Guid Id, Guid MandatoryId, Guid NiceId);

    private HttpClient Recruiter() => factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);

    private HttpClient Agent() => factory.CreateAuthenticatedClient([PolicyNames.Agent]);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private async Task<Posting> CreatePostingAsync()
    {
        using var recruiter = Recruiter();
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = "Screening posting", description = "Screening posting description" }, CancellationToken.None);
        var id = Guid.Parse((await ReadAsync(created)).GetProperty("id").GetString()!);
        (await recruiter.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "C# and .NET", kind = "Mandatory", weight = 5 }, CancellationToken.None)).Dispose();
        using var withRequirements = await recruiter.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "Team leadership", kind = "NiceToHave", weight = 2 }, CancellationToken.None);
        (await recruiter.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None)).Dispose();
        var requirements = (await ReadAsync(withRequirements)).GetProperty("requirements").EnumerateArray().ToList();
        Guid IdOf(string kind) => Guid.Parse(requirements.Single(r => r.GetProperty("kind").GetString() == kind).GetProperty("id").GetString()!);
        return new Posting(id, IdOf("Mandatory"), IdOf("NiceToHave"));
    }

    private async Task<Guid> ApplyAsync(Guid postingId, string cvName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var candidates = scope.ServiceProvider.GetRequiredService<ICandidateRepository>();
        if (!await candidates.CvNameExistsAsync(CvName.Create(cvName), CancellationToken.None))
        {
            await scope.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync(cvName, DemoCvCatalogue.Find(cvName).Render(), CancellationToken.None);
        }

        var result = await scope.ServiceProvider.GetRequiredService<ApplicationSubmissionService>()
            .ApplyAsync(postingId, cvName, ApplicationPurpose.Recruitment, CancellationToken.None);
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Id FROM dbo.Applications WHERE ReferenceNumber = @reference", connection);
        command.Parameters.AddWithValue("@reference", result.ReferenceNumber);
        var id = (Guid)command.ExecuteScalar()!;

        // Distinct submission times make "the oldest" unambiguous.
        await Task.Delay(20);
        return id;
    }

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

    private static async Task<HttpResponseMessage> StartAsync(HttpClient recruiter, Guid postingId, int count) =>
        await recruiter.PostAsJsonAsync($"/job-postings/{postingId}/screening-runs", new { count }, CancellationToken.None);

    private async Task<Guid> StartOkAsync(Guid postingId, int count)
    {
        using var recruiter = Recruiter();
        using var response = await StartAsync(recruiter, postingId, count);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return Guid.Parse((await ReadAsync(response)).GetProperty("runId").GetString()!);
    }

    private static async Task<string> QuoteAsync(HttpClient agent, Guid runId, Guid applicationId)
    {
        using var response = await agent.GetAsync($"/agent/runs/{runId}/applications/{applicationId}/cv", CancellationToken.None);
        return (await ReadAsync(response)).GetProperty("cvText").GetString()!.Replace('\n', ' ').Trim()[..30].Trim();
    }

    private static object AssessmentBody(Posting posting, Guid applicationId, string quote, int score) => new
    {
        applicationId,
        score,
        recommendation = "Shortlist",
        rationale = "Solid match.",
        evidence = new[]
        {
            new { requirementId = posting.MandatoryId, level = "Met", cvQuote = quote },
            new { requirementId = posting.NiceId, level = "NotMet", cvQuote = string.Empty },
        },
    };

    [Fact]
    public async Task Screens_the_oldest_new_applications_end_to_end_with_a_fake_agent()
    {
        var posting = await CreatePostingAsync();
        var oldest = await ApplyAsync(posting.Id, StrongCv);
        var second = await ApplyAsync(posting.Id, SecondCv);
        var newest = await ApplyAsync(posting.Id, ThirdCv);
        using var recruiter = Recruiter();

        using var eligible = await recruiter.GetAsync($"/job-postings/{posting.Id}/screening-eligible-count", CancellationToken.None);
        var eligibleBody = await ReadAsync(eligible);
        Assert.Equal(3, eligibleBody.GetProperty("count").GetInt32());
        Assert.Equal(50, eligibleBody.GetProperty("maxPerRun").GetInt32());

        var runId = await StartOkAsync(posting.Id, 2);

        var started = Assert.Single(factory.Agent.Started, run => run.RunId == runId);
        Assert.Equal(ScreeningMode.Shortlist, started.Mode);
        Assert.Equal(new AgentRunLimits(40, 1m), started.Limits);
        Assert.Equal("Running", Scalar("SELECT Status FROM dbo.ScreeningRuns WHERE Id = @id", [("@id", runId)]));
        Assert.Equal("2", Scalar("SELECT COUNT(*) FROM dbo.ScreeningRunApplications WHERE ScreeningRunId = @id AND ApplicationId IN (@a, @b)", [("@id", runId), ("@a", oldest), ("@b", second)]));
        Assert.Equal("2", Scalar("SELECT COUNT(*) FROM dbo.ScreeningRunApplications WHERE ScreeningRunId = @id", [("@id", runId)]));

        using var running = await recruiter.GetAsync($"/screening-runs/{runId}", CancellationToken.None);
        var runningBody = await ReadAsync(running);
        Assert.Equal("Running", runningBody.GetProperty("status").GetString());
        Assert.Equal(0, runningBody.GetProperty("assessedCount").GetInt32());
        Assert.Equal(2, runningBody.GetProperty("totalCount").GetInt32());

        using var agent = Agent();
        foreach (var (applicationId, score) in new[] { (oldest, 90), (second, 70) })
        {
            using var assessment = await agent.PostAsJsonAsync($"/agent/runs/{runId}/assessments", AssessmentBody(posting, applicationId, await QuoteAsync(agent, runId, applicationId), score), CancellationToken.None);
            Assert.Equal(HttpStatusCode.Created, assessment.StatusCode);
        }

        using var proposal = await agent.PostAsJsonAsync(
            $"/agent/runs/{runId}/shortlist-proposal",
            new { items = new[] { new { applicationId = oldest, rank = 1, justification = "Best match." } }, summary = "One strong candidate." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, proposal.StatusCode);
        using var completion = await agent.PostAsJsonAsync($"/agent/runs/{runId}/completion", new { status = "Completed", turns = 7, costUsd = 0.25 }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);

        using var finished = await recruiter.GetAsync($"/screening-runs/{runId}", CancellationToken.None);
        var body = await ReadAsync(finished);
        Assert.Equal("Completed", body.GetProperty("status").GetString());
        Assert.Equal(2, body.GetProperty("assessedCount").GetInt32());
        Assert.Equal(7, body.GetProperty("turns").GetInt32());
        Assert.Equal(0.25m, body.GetProperty("costUsd").GetDecimal());
        var assessments = body.GetProperty("assessments").EnumerateArray().ToList();
        Assert.Equal([90, 70], assessments.Select(a => a.GetProperty("score").GetInt32()));
        Assert.Equal(StrongCv, assessments[0].GetProperty("cvName").GetString());
        var evidence = assessments[0].GetProperty("evidence").EnumerateArray().Single(e => e.GetProperty("level").GetString() == "Met");
        Assert.Equal("C# and .NET", evidence.GetProperty("requirementDescription").GetString());
        Assert.Equal("One strong candidate.", body.GetProperty("proposal").GetProperty("summary").GetString());
        Assert.Equal("PendingReview", body.GetProperty("proposal").GetProperty("status").GetString());

        Assert.Equal("Assessed", Scalar("SELECT Stage FROM dbo.Applications WHERE Id = @id", [("@id", oldest)]));
        Assert.Equal("New", Scalar("SELECT Stage FROM dbo.Applications WHERE Id = @id", [("@id", newest)]));

        using var history = await recruiter.GetAsync($"/job-postings/{posting.Id}/screening-runs", CancellationToken.None);
        var historyItem = Assert.Single((await ReadAsync(history)).EnumerateArray());
        Assert.Equal(runId.ToString(), historyItem.GetProperty("id").GetString());
        Assert.True(historyItem.GetProperty("hasProposal").GetBoolean());

        using var pipeline = await recruiter.GetAsync($"/job-postings/{posting.Id}/applications", CancellationToken.None);
        var items = (await ReadAsync(pipeline)).EnumerateArray().ToList();
        var latest = items.Single(item => item.GetProperty("id").GetString() == oldest.ToString()).GetProperty("latestAssessment");
        Assert.Equal(90, latest.GetProperty("score").GetInt32());
        Assert.Equal("Shortlist", latest.GetProperty("recommendation").GetString());
        Assert.Equal(JsonValueKind.Null, items.Single(item => item.GetProperty("id").GetString() == newest.ToString()).GetProperty("latestAssessment").ValueKind);

        using var after = await recruiter.GetAsync($"/job-postings/{posting.Id}/screening-eligible-count", CancellationToken.None);
        Assert.Equal(1, (await ReadAsync(after)).GetProperty("count").GetInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task A_count_outside_the_limits_is_rejected(int count)
    {
        var posting = await CreatePostingAsync();
        await ApplyAsync(posting.Id, StrongCv);
        using var recruiter = Recruiter();

        using var response = await StartAsync(recruiter, posting.Id, count);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("screening.invalid_count", (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_posting_without_new_applications_has_nothing_to_screen()
    {
        var posting = await CreatePostingAsync();
        using var recruiter = Recruiter();

        using var response = await StartAsync(recruiter, posting.Id, 1);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("screening.nothing_to_screen", (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_recent_runs_of_all_postings_list_the_newest_first_with_their_posting()
    {
        var first = await CreatePostingAsync();
        var second = await CreatePostingAsync();
        await ApplyAsync(first.Id, StrongCv);
        await ApplyAsync(second.Id, SecondCv);
        var older = await StartOkAsync(first.Id, 1);
        var newer = await StartOkAsync(second.Id, 1);
        using var recruiter = Recruiter();

        using var response = await recruiter.GetAsync("/screening-runs?limit=100", CancellationToken.None);

        // Other tests share the database, so their runs may be listed too.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = (await ReadAsync(response)).EnumerateArray().ToList();
        var created = items.Select(item => item.GetProperty("createdAt").GetDateTimeOffset()).ToList();
        Assert.Equal(created.OrderByDescending(value => value), created);
        var ids = items.Select(item => item.GetProperty("id").GetString()).ToList();
        Assert.True(ids.IndexOf(newer.ToString()) is >= 0 and var newerIndex && newerIndex < ids.IndexOf(older.ToString()), "the newer run is listed before the older one");
        var newest = items.Single(item => item.GetProperty("id").GetString() == newer.ToString());
        Assert.Equal(second.Id.ToString(), newest.GetProperty("jobPostingId").GetString());
        Assert.Equal(first.Id.ToString(), items.Single(item => item.GetProperty("id").GetString() == older.ToString()).GetProperty("jobPostingId").GetString());
        Assert.Equal("Running", newest.GetProperty("status").GetString());
        Assert.Equal(1, newest.GetProperty("totalCount").GetInt32());

        using var limited = await recruiter.GetAsync("/screening-runs?limit=1", CancellationToken.None);
        Assert.Single((await ReadAsync(limited)).EnumerateArray());
    }

    [Fact]
    public async Task An_unknown_posting_or_run_is_not_found()
    {
        using var recruiter = Recruiter();

        using var start = await StartAsync(recruiter, Guid.NewGuid(), 1);
        using var run = await recruiter.GetAsync($"/screening-runs/{Guid.NewGuid()}", CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, start.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, run.StatusCode);
    }

    [Fact]
    public async Task An_unavailable_agent_fails_the_run_with_a_friendly_bad_gateway()
    {
        var posting = await CreatePostingAsync();
        var application = await ApplyAsync(posting.Id, StrongCv);
        using var recruiter = Recruiter();

        factory.Agent.Unavailable = true;
        try
        {
            using var response = await StartAsync(recruiter, posting.Id, 1);

            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
            Assert.Equal("screening.agent_unavailable", (await ReadAsync(response)).GetProperty("code").GetString());
        }
        finally
        {
            factory.Agent.Unavailable = false;
        }

        Assert.Equal("Failed", Scalar("SELECT Status FROM dbo.ScreeningRuns WHERE JobPostingId = @id", [("@id", posting.Id)]));
        Assert.Equal("New", Scalar("SELECT Stage FROM dbo.Applications WHERE Id = @id", [("@id", application)]));
    }

    private ScreeningRunService ServiceWith(AsyncServiceScope scope, ScreeningOptions options) =>
        new(
            scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>(),
            scope.ServiceProvider.GetRequiredService<IApplicationRepository>(),
            scope.ServiceProvider.GetRequiredService<IJobPostingRepository>(),
            factory.Agent,
            new DailyBudgetService(scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>(), scope.ServiceProvider.GetRequiredService<IClock>(), Options.Create(options)),
            scope.ServiceProvider.GetRequiredService<IUnitOfWork>(),
            scope.ServiceProvider.GetRequiredService<IClock>(),
            Options.Create(options));

    [Fact]
    public async Task The_daily_budget_counts_the_runs_of_today_in_the_database()
    {
        var posting = await CreatePostingAsync();
        await ApplyAsync(posting.Id, StrongCv);
        await StartOkAsync(posting.Id, 1);
        await ApplyAsync(posting.Id, SecondCv);
        await using var scope = factory.Services.CreateAsyncScope();

        // The runs that are still going reserve their full budget, so another 1.00 does not fit.
        var tight = ServiceWith(scope, new ScreeningOptions { DailyBudgetUsd = AlreadySpentToday() + 0.5m });
        var exception = await Assert.ThrowsAsync<ClippyJobs.Common.Abstractions.Exceptions.ConflictException>(() => tight.StartAsync(posting.Id, 1, CancellationToken.None));

        Assert.Equal("screening.daily_budget_exceeded", exception.Code);
    }

    private decimal AlreadySpentToday() =>
        decimal.Parse(
            Scalar("SELECT COALESCE(SUM(CASE WHEN Status IN ('Pending', 'Running', 'TimedOut') THEN CASE WHEN CostUsd > MaxBudgetUsd THEN CostUsd ELSE MaxBudgetUsd END ELSE CostUsd END), 0) FROM dbo.ScreeningRuns WHERE CreatedAt >= CAST(SYSUTCDATETIME() AS date)", []),
            System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task A_stale_run_times_out_and_the_agent_endpoints_then_reject_it()
    {
        var posting = await CreatePostingAsync();
        var application = await ApplyAsync(posting.Id, StrongCv);
        var runId = await StartOkAsync(posting.Id, 1);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var timedOut = await ServiceWith(scope, new ScreeningOptions { RunTimeoutMinutes = 0 }).TimeOutStaleRunsAsync(CancellationToken.None);
            Assert.True(timedOut >= 1);
        }

        Assert.Equal("TimedOut", Scalar("SELECT Status FROM dbo.ScreeningRuns WHERE Id = @id", [("@id", runId)]));
        using var agent = Agent();
        using var job = await agent.GetAsync($"/agent/runs/{runId}/job", CancellationToken.None);
        using var assessment = await agent.PostAsJsonAsync($"/agent/runs/{runId}/assessments", new { applicationId = application }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, job.StatusCode);
        Assert.Equal("screening.run_not_running", (await ReadAsync(job)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, assessment.StatusCode);
        Assert.Equal(
            "1",
            Scalar("SELECT COUNT(*) FROM dbo.AuditLogEntries WHERE EntityType = 'ScreeningRun' AND EntityId = @id AND Actor = 'System' AND Action LIKE '%TimedOut%'", [("@id", runId.ToString())]));
    }

    [Theory]
    [InlineData("POST", "/job-postings/00000000-0000-0000-0000-000000000001/screening-runs")]
    [InlineData("GET", "/job-postings/00000000-0000-0000-0000-000000000001/screening-runs")]
    [InlineData("GET", "/job-postings/00000000-0000-0000-0000-000000000001/screening-eligible-count")]
    [InlineData("GET", "/screening-runs/00000000-0000-0000-0000-000000000001")]
    [InlineData("GET", "/screening-runs")]
    public async Task Only_recruiters_may_use_the_screening_endpoints(string method, string url)
    {
        using var anonymous = factory.CreateClient();
        using var agent = Agent();

        using var anonymousResponse = await anonymous.SendAsync(Request(method, url), CancellationToken.None);
        using var agentResponse = await agent.SendAsync(Request(method, url), CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, agentResponse.StatusCode);
    }

    private static HttpRequestMessage Request(string method, string url) =>
        new(new HttpMethod(method), url) { Content = method == "POST" ? JsonContent.Create(new { count = 1 }) : null };

    [Fact]
    public async Task Anonymous_applications_never_create_runs()
    {
        var posting = await CreatePostingAsync();
        var before = factory.Agent.Started.Count;
        var runsBefore = Scalar("SELECT COUNT(*) FROM dbo.ScreeningRuns", []);
        await EnsureRegisteredAsync(StrongCv);
        using var anonymous = factory.CreateClient();

        using var response = await anonymous.PostAsJsonAsync($"/public/job-postings/{posting.Id}/applications", new { cvName = StrongCv }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(runsBefore, Scalar("SELECT COUNT(*) FROM dbo.ScreeningRuns", []));
        Assert.Equal(before, factory.Agent.Started.Count);
    }

    private async Task EnsureRegisteredAsync(string cvName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        if (!await scope.ServiceProvider.GetRequiredService<ICandidateRepository>().CvNameExistsAsync(CvName.Create(cvName), CancellationToken.None))
        {
            await scope.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync(cvName, DemoCvCatalogue.Find(cvName).Render(), CancellationToken.None);
        }
    }
}
