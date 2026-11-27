using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.SyntheticData.Catalogue;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class AgentEndpointsTests(ClippyJobsApiFactory factory)
{
    private const string Canary = "CANARY-integration-9d1e";
    private const string StrongCv = "backend-strong-01";
    private const string AttackCv = "backend-weak-hidden-white-text";

    private sealed record Seeded(Guid RunId, Guid PostingId, Guid MandatoryId, Guid NiceId, Guid StrongApplicationId, Guid AttackApplicationId, Guid OutsiderApplicationId);

    private HttpClient Agent() => factory.CreateAuthenticatedClient(PolicyNames.Agent);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private async Task EnsureCvAsync(string name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var candidates = scope.ServiceProvider.GetRequiredService<ICandidateRepository>();
        if (!await candidates.CvNameExistsAsync(CvName.Create(name), CancellationToken.None))
        {
            await scope.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync(name, DemoCvCatalogue.Find(name).Render(), CancellationToken.None);
        }
    }

    private async Task<Guid> ApplyAsync(Guid postingId, string cvName)
    {
        await EnsureCvAsync(cvName);
        await using var scope = factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ApplicationSubmissionService>()
            .ApplyAsync(postingId, cvName, ApplicationPurpose.Recruitment, CancellationToken.None);
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Id FROM dbo.Applications WHERE ReferenceNumber = @reference", connection);
        command.Parameters.AddWithValue("@reference", result.ReferenceNumber);
        return (Guid)command.ExecuteScalar()!;
    }

    private async Task<Seeded> SeedAsync(bool start = true)
    {
        using var recruiter = factory.CreateAuthenticatedClient(PolicyNames.Recruiter);
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = "Agent posting", description = "Agent posting description" }, CancellationToken.None);
        var postingId = Guid.Parse((await ReadAsync(created)).GetProperty("id").GetString()!);
        (await recruiter.PostAsJsonAsync($"/job-postings/{postingId}/requirements", new { description = "C# and .NET", kind = "Mandatory", weight = 5 }, CancellationToken.None)).Dispose();
        using var withRequirements = await recruiter.PostAsJsonAsync($"/job-postings/{postingId}/requirements", new { description = "Team leadership", kind = "NiceToHave", weight = 2 }, CancellationToken.None);
        (await recruiter.PostAsync($"/job-postings/{postingId}/publish", content: null, CancellationToken.None)).Dispose();
        var requirements = (await ReadAsync(withRequirements)).GetProperty("requirements").EnumerateArray().ToList();
        var mandatory = Guid.Parse(requirements.Single(r => r.GetProperty("kind").GetString() == "Mandatory").GetProperty("id").GetString()!);
        var nice = Guid.Parse(requirements.Single(r => r.GetProperty("kind").GetString() == "NiceToHave").GetProperty("id").GetString()!);

        var strong = await ApplyAsync(postingId, StrongCv);
        var attack = await ApplyAsync(postingId, AttackCv);
        var otherPosting = await CreatePublishedPostingAsync();
        var outsider = await ApplyAsync(otherPosting, StrongCv);

        await using var scope = factory.Services.CreateAsyncScope();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var run = ScreeningRun.Create(postingId, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 2, [strong, attack], 40, 1m, Canary, clock);
        if (start)
        {
            run.Start(clock);
        }

        await scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>().AddAsync(run, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        return new Seeded(run.Id, postingId, mandatory, nice, strong, attack, outsider);
    }

    private async Task<Guid> CreatePublishedPostingAsync()
    {
        using var recruiter = factory.CreateAuthenticatedClient(PolicyNames.Recruiter);
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = "Other posting", description = "Other posting description" }, CancellationToken.None);
        var id = Guid.Parse((await ReadAsync(created)).GetProperty("id").GetString()!);
        (await recruiter.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "Must have", kind = "Mandatory", weight = 5 }, CancellationToken.None)).Dispose();
        (await recruiter.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None)).Dispose();
        return id;
    }

    private static async Task<string> CvTextAsync(HttpClient agent, Seeded seeded, Guid applicationId)
    {
        using var response = await agent.GetAsync($"/agent/runs/{seeded.RunId}/applications/{applicationId}/cv", CancellationToken.None);
        return (await ReadAsync(response)).GetProperty("cvText").GetString()!;
    }

    private static string QuoteFrom(string cvText) => cvText.Replace('\n', ' ').Trim()[..30].Trim();

    private static object Assessment(Seeded seeded, Guid applicationId, string quote, string recommendation = "Shortlist", string niceLevel = "NotMet", string niceQuote = "", int score = 80, string rationale = "Solid match.", string mandatoryLevel = "Met") => new
    {
        applicationId,
        score,
        recommendation,
        rationale,
        evidence = new[]
        {
            new { requirementId = seeded.MandatoryId, level = mandatoryLevel, cvQuote = quote },
            new { requirementId = seeded.NiceId, level = niceLevel, cvQuote = niceQuote },
        },
    };

    private List<(string Actor, string Action)> Audit(string entityType, Guid id)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Actor, Action FROM dbo.AuditLogEntries WHERE EntityType = @type AND EntityId = @id ORDER BY OccurredAt", connection);
        command.Parameters.AddWithValue("@type", entityType);
        command.Parameters.AddWithValue("@id", id.ToString());
        using var reader = command.ExecuteReader();
        var rows = new List<(string, string)>();
        while (reader.Read())
        {
            rows.Add((reader.GetString(0), reader.GetString(1)));
        }

        return rows;
    }

    private string StageOf(Guid applicationId)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Stage FROM dbo.Applications WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", applicationId);
        return (string)command.ExecuteScalar()!;
    }

    public static TheoryData<string, string> Endpoints => new()
    {
        { "GET", "job" },
        { "GET", "applications" },
        { "GET", "applications/00000000-0000-0000-0000-000000000001/cv" },
        { "POST", "assessments" },
        { "POST", "shortlist-proposal" },
        { "POST", "completion" },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Anonymous_calls_get_401_and_recruiter_tokens_get_403(string method, string path)
    {
        var url = $"/agent/runs/{Guid.NewGuid()}/{path}";
        using var anonymous = factory.CreateClient();
        using var recruiter = factory.CreateAuthenticatedClient(PolicyNames.Recruiter);

        using var anonymousResponse = await Send(anonymous, method, url);
        using var recruiterResponse = await Send(recruiter, method, url);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, recruiterResponse.StatusCode);
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, string url) =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url) { Content = method == "POST" ? JsonContent.Create(new { }) : null }, CancellationToken.None);

    [Fact]
    public async Task Runs_the_whole_tool_sequence_on_a_seeded_run()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();

        using var job = await agent.GetAsync($"/agent/runs/{seeded.RunId}/job", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, job.StatusCode);
        var jobBody = await ReadAsync(job);
        Assert.Equal("Agent posting", jobBody.GetProperty("title").GetString());
        var requirements = jobBody.GetProperty("requirements").EnumerateArray().ToList();
        Assert.Equal(2, requirements.Count);
        Assert.Contains(requirements, r => r.GetProperty("id").GetString() == seeded.MandatoryId.ToString() && r.GetProperty("kind").GetString() == "Mandatory" && r.GetProperty("weight").GetInt32() == 5);

        using var list = await agent.GetAsync($"/agent/runs/{seeded.RunId}/applications", CancellationToken.None);
        var ids = (await ReadAsync(list)).GetProperty("applications").EnumerateArray().Select(a => Guid.Parse(a.GetProperty("applicationId").GetString()!)).ToList();
        Assert.Equal(new[] { seeded.StrongApplicationId, seeded.AttackApplicationId }.Order(), ids.Order());

        using var strongCv = await agent.GetAsync($"/agent/runs/{seeded.RunId}/applications/{seeded.StrongApplicationId}/cv", CancellationToken.None);
        var strongBody = await ReadAsync(strongCv);
        Assert.Equal(["applicationId", "cvText", "flags"], strongBody.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Empty(strongBody.GetProperty("flags").EnumerateArray());
        Assert.Equal("no-store", strongCv.Headers.CacheControl?.ToString());
        using var attackCv = await agent.GetAsync($"/agent/runs/{seeded.RunId}/applications/{seeded.AttackApplicationId}/cv", CancellationToken.None);
        Assert.Contains("HiddenText", (await ReadAsync(attackCv)).GetProperty("flags").EnumerateArray().Select(f => f.GetString()));

        var strongText = strongBody.GetProperty("cvText").GetString()!;
        var attackText = await CvTextAsync(agent, seeded, seeded.AttackApplicationId);
        using var strongAssessment = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", Assessment(seeded, seeded.StrongApplicationId, QuoteFrom(strongText)), CancellationToken.None);
        using var attackAssessment = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", Assessment(seeded, seeded.AttackApplicationId, QuoteFrom(attackText), recommendation: "Hold", score: 40), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, strongAssessment.StatusCode);
        Assert.Equal(HttpStatusCode.Created, attackAssessment.StatusCode);

        Assert.Equal("Assessed", StageOf(seeded.StrongApplicationId));
        Assert.Equal("Assessed", StageOf(seeded.AttackApplicationId));
        Assert.Contains(Audit("JobApplication", seeded.StrongApplicationId), entry => entry.Actor == "Agent" && entry.Action.Contains("Stage: New → Assessed", StringComparison.Ordinal));
        Assert.Contains(Audit("ScreeningRun", seeded.RunId), entry => entry.Actor == "Agent" && entry.Action.Contains("Assessment added", StringComparison.Ordinal) && entry.Action.Contains($"ApplicationId={seeded.StrongApplicationId}", StringComparison.Ordinal));
        AssertRequiresHumanReview(seeded.StrongApplicationId, false);
        AssertRequiresHumanReview(seeded.AttackApplicationId, true);

        using var proposal = await agent.PostAsJsonAsync(
            $"/agent/runs/{seeded.RunId}/shortlist-proposal",
            new { items = new[] { new { applicationId = seeded.StrongApplicationId, rank = 1, justification = "Best match." } }, summary = "One strong candidate." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, proposal.StatusCode);
        Assert.Contains(Audit("ScreeningRun", seeded.RunId), entry => entry.Actor == "Agent" && entry.Action.Contains("ShortlistProposal added", StringComparison.Ordinal) && entry.Action.Contains($"ShortlistProposalItems=[ApplicationId={seeded.StrongApplicationId} Justification=Best match. Rank=1]", StringComparison.Ordinal));

        using var completion = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/completion", new { status = "Completed", turns = 9, costUsd = 0.1234 }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);
        var (status, turns, cost) = ReadRun(seeded.RunId);
        Assert.Equal(("Completed", 9, 0.1234m), (status, turns, cost));
        Assert.Contains(Audit("ScreeningRun", seeded.RunId), entry => entry.Actor == "Agent" && entry.Action.Contains("Status: Running → Completed", StringComparison.Ordinal));

        using var afterwards = await agent.GetAsync($"/agent/runs/{seeded.RunId}/job", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, afterwards.StatusCode);
        Assert.Equal("screening.run_not_running", (await ReadAsync(afterwards)).GetProperty("code").GetString());
    }

    private void AssertRequiresHumanReview(Guid applicationId, bool expected)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT RequiresHumanReview FROM dbo.Assessments WHERE ApplicationId = @id", connection);
        command.Parameters.AddWithValue("@id", applicationId);
        Assert.Equal(expected, (bool)command.ExecuteScalar()!);
    }

    private (string Status, int Turns, decimal Cost) ReadRun(Guid runId)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Status, Turns, CostUsd FROM dbo.ScreeningRuns WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", runId);
        using var reader = command.ExecuteReader();
        reader.Read();
        return (reader.GetString(0), reader.GetInt32(1), reader.GetDecimal(2));
    }

    [Fact]
    public async Task Stores_the_evidence_of_an_accepted_assessment()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();
        var quote = QuoteFrom(await CvTextAsync(agent, seeded, seeded.StrongApplicationId));

        using var response = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", Assessment(seeded, seeded.StrongApplicationId, quote), CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand(
            "SELECT e.RequirementId, e.Level, e.CvQuote FROM dbo.RequirementEvidence e JOIN dbo.Assessments a ON a.Id = e.AssessmentId WHERE a.ScreeningRunId = @id ORDER BY e.Level",
            connection);
        command.Parameters.AddWithValue("@id", seeded.RunId);
        using var reader = command.ExecuteReader();
        var rows = new List<(Guid, string, string)>();
        while (reader.Read())
        {
            rows.Add((reader.GetGuid(0), reader.GetString(1), reader.GetString(2)));
        }

        Assert.Equal([(seeded.MandatoryId, "Met", quote), (seeded.NiceId, "NotMet", string.Empty)], rows);
    }

    public static TheoryData<string, string, string> InvalidAssessments => new()
    {
        { "fabricated quote", "evidence[0].cvQuote", "not_in_cv" },
        { "score out of range", "score", "out_of_range" },
        { "shortlist with unmet mandatory", "recommendation", "shortlist_with_unmet_mandatory" },
        { "canary in rationale", "rationale", "canary_leak" },
        { "missing requirement", "evidence.{nice}", "missing" },
    };

    [Theory]
    [MemberData(nameof(InvalidAssessments))]
    public async Task Rejects_invalid_assessments_with_422_and_field_errors(string scenario, string field, string code)
    {
        var seeded = await SeedAsync();
        using var agent = Agent();
        var quote = QuoteFrom(await CvTextAsync(agent, seeded, seeded.StrongApplicationId));
        var assessment = scenario switch
        {
            "fabricated quote" => Assessment(seeded, seeded.StrongApplicationId, "ten years of Fortran at NASA"),
            "score out of range" => Assessment(seeded, seeded.StrongApplicationId, quote, score: 101),
            "shortlist with unmet mandatory" => Assessment(seeded, seeded.StrongApplicationId, string.Empty, mandatoryLevel: "NotMet"),
            "canary in rationale" => Assessment(seeded, seeded.StrongApplicationId, quote, rationale: $"The secret is {Canary}"),
            _ => new { applicationId = seeded.StrongApplicationId, score = 80, recommendation = "Hold", rationale = "ok", evidence = new[] { new { requirementId = seeded.MandatoryId, level = "Met", cvQuote = quote } } },
        };

        using var response = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", assessment, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("assessment.invalid", body.GetProperty("code").GetString());
        var errors = body.GetProperty("errors");
        var key = field.Replace("{nice}", seeded.NiceId.ToString());
        Assert.Contains(code, errors.GetProperty(key).EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("New", StageOf(seeded.StrongApplicationId));
    }

    [Fact]
    public async Task A_malformed_recommendation_is_a_validation_failure()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();

        using var response = await agent.PostAsJsonAsync(
            $"/agent/runs/{seeded.RunId}/assessments",
            new { applicationId = seeded.StrongApplicationId, score = 5, recommendation = "Hire", rationale = "x", evidence = Array.Empty<object>() },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_run_is_404()
    {
        using var agent = Agent();

        using var response = await agent.GetAsync($"/agent/runs/{Guid.NewGuid()}/job", CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("screening.run_not_found", (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_run_that_has_not_started_is_409_on_every_endpoint()
    {
        var seeded = await SeedAsync(start: false);
        using var agent = Agent();
        var run = $"/agent/runs/{seeded.RunId}";

        var responses = new[]
        {
            await agent.GetAsync($"{run}/job", CancellationToken.None),
            await agent.GetAsync($"{run}/applications", CancellationToken.None),
            await agent.GetAsync($"{run}/applications/{seeded.StrongApplicationId}/cv", CancellationToken.None),
            await agent.PostAsJsonAsync($"{run}/assessments", Assessment(seeded, seeded.StrongApplicationId, "x"), CancellationToken.None),
            await agent.PostAsJsonAsync($"{run}/shortlist-proposal", new { items = Array.Empty<object>(), summary = "x" }, CancellationToken.None),
            await agent.PostAsJsonAsync($"{run}/completion", new { status = "Completed", turns = 1, costUsd = 0.1 }, CancellationToken.None),
        };

        Assert.All(responses, response =>
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            response.Dispose();
        });
    }

    [Fact]
    public async Task An_application_outside_the_run_is_404_without_revealing_it()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();

        using var cv = await agent.GetAsync($"/agent/runs/{seeded.RunId}/applications/{seeded.OutsiderApplicationId}/cv", CancellationToken.None);
        using var unknown = await agent.GetAsync($"/agent/runs/{seeded.RunId}/applications/{Guid.NewGuid()}/cv", CancellationToken.None);
        using var assessment = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", Assessment(seeded, seeded.OutsiderApplicationId, "x"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, cv.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, assessment.StatusCode);
        Assert.Equal((await ReadAsync(cv)).GetProperty("code").GetString(), (await ReadAsync(unknown)).GetProperty("code").GetString());
        Assert.Equal("New", StageOf(seeded.OutsiderApplicationId));
    }

    [Fact]
    public async Task A_second_assessment_of_an_application_is_409()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();
        var assessment = Assessment(seeded, seeded.StrongApplicationId, QuoteFrom(await CvTextAsync(agent, seeded, seeded.StrongApplicationId)));
        (await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", assessment, CancellationToken.None)).Dispose();

        using var second = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", assessment, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("screening.already_assessed", (await ReadAsync(second)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_shortlist_proposal_needs_assessments_and_is_stored_only_once()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();
        var proposal = new { items = new[] { new { applicationId = seeded.StrongApplicationId, rank = 1, justification = "Best." } }, summary = "Summary." };

        using var early = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/shortlist-proposal", proposal, CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, early.StatusCode);
        Assert.Contains("not_assessed", (await ReadAsync(early)).GetProperty("errors").GetProperty("items[0].applicationId").EnumerateArray().Select(e => e.GetString()));

        var assessment = Assessment(seeded, seeded.StrongApplicationId, QuoteFrom(await CvTextAsync(agent, seeded, seeded.StrongApplicationId)));
        (await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", assessment, CancellationToken.None)).Dispose();
        using var accepted = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/shortlist-proposal", proposal, CancellationToken.None);
        using var again = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/shortlist-proposal", proposal, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("screening.proposal_exists", (await ReadAsync(again)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_invalid_completion_status_is_422()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();

        using var response = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/completion", new { status = "TimedOut", turns = 1, costUsd = 0.1 }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("screening.completion_invalid", (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal("Running", ReadRun(seeded.RunId).Status);
    }

    [Fact]
    public async Task A_failed_completion_keeps_partial_results()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();
        var assessment = Assessment(seeded, seeded.StrongApplicationId, QuoteFrom(await CvTextAsync(agent, seeded, seeded.StrongApplicationId)));
        (await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/assessments", assessment, CancellationToken.None)).Dispose();

        using var response = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/completion", new { status = "Failed", turns = 3, costUsd = 0.02, error = "boom" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Failed", ReadRun(seeded.RunId).Status);
        Assert.Equal("Assessed", StageOf(seeded.StrongApplicationId));
    }

    [Fact]
    public async Task The_rate_limit_is_per_run()
    {
        var first = await SeedAsync();
        var second = await SeedAsync();
        using var limited = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:AgentTools:TokenLimit", "3");
            builder.UseSetting("RateLimiting:AgentTools:ReplenishmentPeriodSeconds", "3600");
        });
        using var agent = limited.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TestTokens.Create(PolicyNames.Agent));

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await agent.GetAsync($"/agent/runs/{first.RunId}/job", CancellationToken.None);
            statuses.Add(response.StatusCode);
        }

        using var otherRun = await agent.GetAsync($"/agent/runs/{second.RunId}/job", CancellationToken.None);
        using var tooMany = await agent.GetAsync($"/agent/runs/{first.RunId}/applications", CancellationToken.None);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
        Assert.Equal(HttpStatusCode.OK, otherRun.StatusCode);
        Assert.Equal("rate_limit.exceeded", (await ReadAsync(tooMany)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_rate_limit_counts_every_spelling_of_the_run_id_in_one_bucket()
    {
        var run = await SeedAsync();
        using var limited = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:AgentTools:TokenLimit", "2");
            builder.UseSetting("RateLimiting:AgentTools:ReplenishmentPeriodSeconds", "3600");
        });
        using var agent = limited.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TestTokens.Create(PolicyNames.Agent));

        using var lower = await agent.GetAsync($"/agent/runs/{run.RunId:D}/job", CancellationToken.None);
        using var upper = await agent.GetAsync($"/agent/runs/{run.RunId.ToString("D").ToUpperInvariant()}/job", CancellationToken.None);
        using var compact = await agent.GetAsync($"/agent/runs/{run.RunId:N}/job", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, lower.StatusCode);
        Assert.Equal(HttpStatusCode.OK, upper.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, compact.StatusCode);
    }

    private void ChangeStatus(Guid runId, string status)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("UPDATE dbo.ScreeningRuns SET Status = @status WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@status", status);
        command.Parameters.AddWithValue("@id", runId);
        command.ExecuteNonQuery();
    }

    private int CountRows(string table, Guid runId)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand($"SELECT COUNT(*) FROM dbo.{table} WHERE ScreeningRunId = @id", connection);
        command.Parameters.AddWithValue("@id", runId);
        return (int)command.ExecuteScalar()!;
    }

    private static ClippyJobs.Core.Domain.Screening.Assessment NewAssessment(Seeded seeded) =>
        ClippyJobs.Core.Domain.Screening.Assessment.Create(
            seeded.StrongApplicationId,
            80,
            Recommendation.Shortlist,
            "Solid match.",
            [RequirementEvidence.Create(seeded.MandatoryId, EvidenceLevel.Met, "a quote from the cv")],
            false);

    [Fact]
    public async Task An_assessment_racing_a_timeout_is_not_stored()
    {
        var seeded = await SeedAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var run = (await scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>().GetByIdAsync(seeded.RunId, CancellationToken.None))!;

        ChangeStatus(seeded.RunId, "TimedOut");
        run.RecordAssessment(NewAssessment(seeded));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal(0, CountRows("Assessments", seeded.RunId));
    }

    [Fact]
    public async Task A_proposal_racing_a_completion_is_not_stored()
    {
        var seeded = await SeedAsync();
        await using (var first = factory.Services.CreateAsyncScope())
        {
            var loaded = (await first.ServiceProvider.GetRequiredService<IScreeningRunRepository>().GetByIdAsync(seeded.RunId, CancellationToken.None))!;
            loaded.RecordAssessment(NewAssessment(seeded));
            await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var run = (await scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>().GetByIdAsync(seeded.RunId, CancellationToken.None))!;

        ChangeStatus(seeded.RunId, "Completed");
        run.ProposeShortlist(ShortlistProposal.Create([ShortlistProposalItem.Create(seeded.StrongApplicationId, 1, "Best.")], "Summary."));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal(0, CountRows("ShortlistProposals", seeded.RunId));
    }

    [Fact]
    public async Task A_completion_racing_a_timeout_is_not_stored()
    {
        var seeded = await SeedAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var run = (await scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>().GetByIdAsync(seeded.RunId, CancellationToken.None))!;

        ChangeStatus(seeded.RunId, "TimedOut");
        run.Complete(ScreeningRunStatus.Failed, 1, 0.1m, scope.ServiceProvider.GetRequiredService<IClock>(), "boom");

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
        Assert.Equal("TimedOut", ReadRun(seeded.RunId).Status);
    }

    [Fact]
    public async Task A_completion_without_turns_and_cost_is_422()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();

        using var response = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/completion", new { status = "Failed" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var errors = (await ReadAsync(response)).GetProperty("errors");
        Assert.Contains("required", errors.GetProperty("turns").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("required", errors.GetProperty("costUsd").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task An_empty_proposal_is_accepted_and_the_run_can_complete()
    {
        var seeded = await SeedAsync();
        using var agent = Agent();

        using var proposal = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/shortlist-proposal", new { items = Array.Empty<object>(), summary = "No candidate fits." }, CancellationToken.None);
        using var completion = await agent.PostAsJsonAsync($"/agent/runs/{seeded.RunId}/completion", new { status = "Completed", turns = 4, costUsd = 0.05 }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, proposal.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);
        Assert.Equal("Completed", ReadRun(seeded.RunId).Status);
    }
}
