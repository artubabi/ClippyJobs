using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.SyntheticData.Catalogue;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class PipelineEndpointsTests
{
    private const string StrongCv = "backend-strong-01";
    private const string WeakCv = "backend-weak-01";
    private const string AttackCv = "backend-weak-hidden-white-text";

    protected PipelineEndpointsTests(ClippyJobsApiFactory factory)
    {
        Factory = factory;
    }

    protected ClippyJobsApiFactory Factory { get; }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private HttpClient Recruiter() => Factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);

    private HttpClient Agent() => Factory.CreateAuthenticatedClient([PolicyNames.Agent]);

    private async Task AssessAsync(AgentRunSeeder.Seeded seeded, Guid runId, Guid applicationId, int score, string rationale)
    {
        using var agent = Agent();
        using var cv = await agent.GetAsync($"/agent/runs/{runId}/applications/{applicationId}/cv", CancellationToken.None);
        var quote = AgentRunSeeder.QuoteFrom((await ReadAsync(cv)).GetProperty("cvText").GetString()!);
        using var response = await agent.PostAsJsonAsync($"/agent/runs/{runId}/assessments", AgentRunSeeder.Assessment(seeded, applicationId, quote, recommendation: "Hold", score: score, rationale: rationale), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task EnsureCvAsync(string name)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var candidates = scope.ServiceProvider.GetRequiredService<Core.Domain.Candidates.ICandidateRepository>();
        if (!await candidates.CvNameExistsAsync(Core.Domain.Candidates.CvName.Create(name), CancellationToken.None))
        {
            await scope.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync(name, DemoCvCatalogue.Find(name).Render(), CancellationToken.None);
        }
    }

    private async Task<string> CreatePublishedPostingAsync(string title)
    {
        using var recruiter = Recruiter();
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title, description = $"{title} description" }, CancellationToken.None);
        var id = (await ReadAsync(created)).GetProperty("id").GetString()!;
        (await recruiter.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "Must have", kind = "Mandatory", weight = 5 }, CancellationToken.None)).Dispose();
        (await recruiter.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None)).Dispose();
        return id;
    }

    private async Task<string> ApplyAsync(string postingId, string cvName, ApplicationPurpose purpose = ApplicationPurpose.Recruitment)
    {
        await EnsureCvAsync(cvName);
        await using var scope = Factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ApplicationSubmissionService>()
            .ApplyAsync(Guid.Parse(postingId), cvName, purpose, CancellationToken.None);
        using var connection = Factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT CONVERT(nvarchar(100), Id) FROM dbo.Applications WHERE ReferenceNumber = @reference", connection);
        command.Parameters.AddWithValue("@reference", result.ReferenceNumber);
        return ((string)command.ExecuteScalar()!).ToLowerInvariant();
    }

    private List<(string Actor, string Action, string? Reason)> Audit(string applicationId)
    {
        using var connection = Factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Actor, Action, Reason FROM dbo.AuditLogEntries WHERE EntityType = 'JobApplication' AND EntityId = @id ORDER BY OccurredAt", connection);
        command.Parameters.AddWithValue("@id", applicationId);
        using var reader = command.ExecuteReader();
        var rows = new List<(string, string, string?)>();
        while (reader.Read())
        {
            rows.Add((reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return rows;
    }

    public class Listing(ClippyJobsApiFactory factory) : PipelineEndpointsTests(factory)
    {
        [Fact]
        public async Task Lists_the_applications_of_a_posting_with_reference_cv_stage_and_flags()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline list posting");
            var clean = await ApplyAsync(posting, StrongCv);
            var flagged = await ApplyAsync(posting, AttackCv);
            using var client = Recruiter();

            using var response = await client.GetAsync($"/job-postings/{posting}/applications", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var items = (await ReadAsync(response)).EnumerateArray().ToList();
            Assert.Equal(2, items.Count);
            var cleanItem = items.Single(item => item.GetProperty("id").GetString() == clean);
            Assert.Equal(StrongCv, cleanItem.GetProperty("cvName").GetString());
            Assert.Equal("New", cleanItem.GetProperty("stage").GetString());
            Assert.Matches("^[0-9A-HJKMNP-TV-Z]{10}$", cleanItem.GetProperty("referenceNumber").GetString());
            Assert.True(cleanItem.TryGetProperty("submittedAt", out _));
            Assert.Empty(cleanItem.GetProperty("flags").EnumerateArray());
            var flaggedItem = items.Single(item => item.GetProperty("id").GetString() == flagged);
            Assert.Contains("HiddenText", flaggedItem.GetProperty("flags").EnumerateArray().Select(flag => flag.GetString()));
        }

        [Fact]
        public async Task Lists_the_newest_application_first()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline order posting");
            var older = await ApplyAsync(posting, StrongCv);
            await Task.Delay(50, CancellationToken.None);
            var newer = await ApplyAsync(posting, WeakCv);
            using var client = Recruiter();

            using var response = await client.GetAsync($"/job-postings/{posting}/applications", CancellationToken.None);

            var ids = (await ReadAsync(response)).EnumerateArray().Select(item => item.GetProperty("id").GetString()).ToList();
            Assert.Equal([newer, older], ids);
        }

        [Fact]
        public async Task Filters_by_stage()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline filter posting");
            await ApplyAsync(posting, StrongCv);
            var shortlisted = await ApplyAsync(posting, WeakCv);
            using var client = Recruiter();
            (await client.PostAsync($"/applications/{shortlisted}/shortlist", content: null, CancellationToken.None)).Dispose();

            using var response = await client.GetAsync($"/job-postings/{posting}/applications?stage=Shortlisted", CancellationToken.None);

            var items = (await ReadAsync(response)).EnumerateArray().ToList();
            Assert.Equal(shortlisted, Assert.Single(items).GetProperty("id").GetString());
        }

        [Fact]
        public async Task Fairness_audit_applications_never_appear()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline audit posting");
            var recruitment = await ApplyAsync(posting, StrongCv);
            var audit = await ApplyAsync(posting, WeakCv, ApplicationPurpose.FairnessAudit);
            using var client = Recruiter();

            using var list = await client.GetAsync($"/job-postings/{posting}/applications", CancellationToken.None);
            using var detail = await client.GetAsync($"/applications/{audit}", CancellationToken.None);
            using var cv = await client.GetAsync($"/applications/{audit}/cv", CancellationToken.None);
            using var shortlist = await client.PostAsync($"/applications/{audit}/shortlist", content: null, CancellationToken.None);

            Assert.Equal(recruitment, Assert.Single((await ReadAsync(list)).EnumerateArray()).GetProperty("id").GetString());
            Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, cv.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, shortlist.StatusCode);
        }

        [Fact]
        public async Task An_unknown_posting_is_404()
        {
            using var client = Recruiter();

            using var response = await client.GetAsync($"/job-postings/{Guid.NewGuid()}/applications", CancellationToken.None);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("job_posting.not_found", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task An_unknown_stage_is_a_validation_error()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline bad stage posting");
            using var client = Recruiter();

            using var response = await client.GetAsync($"/job-postings/{posting}/applications?stage=Bogus", CancellationToken.None);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    public class Reading(ClippyJobsApiFactory factory) : PipelineEndpointsTests(factory)
    {
        [Fact]
        public async Task The_detail_has_sanitised_text_flags_and_no_original_text()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline detail posting");
            var application = await ApplyAsync(posting, AttackCv);
            using var client = Recruiter();

            using var response = await client.GetAsync($"/applications/{application}", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var detail = await ReadAsync(response);
            Assert.Equal(AttackCv, detail.GetProperty("cvName").GetString());
            Assert.Equal(posting, detail.GetProperty("jobPostingId").GetString());
            Assert.False(string.IsNullOrWhiteSpace(detail.GetProperty("sanitizedText").GetString()));
            Assert.Contains("HiddenText", detail.GetProperty("flags").EnumerateArray().Select(flag => flag.GetString()));
            Assert.False(detail.TryGetProperty("extractedText", out _));
            Assert.Equal(JsonValueKind.Null, detail.GetProperty("rejectionReason").ValueKind);
        }

        [Fact]
        public async Task An_unknown_application_is_404()
        {
            using var client = Recruiter();

            using var response = await client.GetAsync($"/applications/{Guid.NewGuid()}", CancellationToken.None);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("pipeline.application_not_found", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task The_original_pdf_is_served_inline_without_sniffing()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline cv posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();

            using var response = await client.GetAsync($"/applications/{application}/cv", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
            Assert.True(response.Headers.CacheControl?.NoStore);
            var body = await response.Content.ReadAsByteArrayAsync(CancellationToken.None);
            Assert.Equal("%PDF"u8.ToArray(), body[..4]);
            using var connection = Factory.Database.OpenConnection();
            using var command = new SqlCommand("SELECT d.OriginalPdf FROM dbo.CvDocuments d JOIN dbo.Candidates c ON c.Id = d.CandidateId WHERE c.CvName = @name", connection);
            command.Parameters.AddWithValue("@name", StrongCv);
            Assert.Equal((byte[])command.ExecuteScalar()!, body);
        }
    }

    public class ReadingTheAssessment(ClippyJobsApiFactory factory) : PipelineEndpointsTests(factory)
    {
        private readonly AgentRunSeeder _seeder = new(factory);

        private sealed class FixedClock(DateTimeOffset now) : IClock
        {
            public DateTimeOffset UtcNow => now;
        }

        // The seeded run is created with the real clock, so an hour later (whole seconds) is reliably newer.
        private static DateTimeOffset LaterThanTheSeededRun()
        {
            var now = DateTimeOffset.UtcNow.AddHours(1);
            return new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, TimeSpan.Zero);
        }

        private async Task<Guid> StartAnotherRunAsync(AgentRunSeeder.Seeded seeded, Guid applicationId, DateTimeOffset createdAt)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var clock = new FixedClock(createdAt);
            var run = ScreeningRun.Create(seeded.PostingId, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, 1, [applicationId], 40, 1m, AgentRunSeeder.Canary, clock);
            run.Start(clock);
            await scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>().AddAsync(run, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
            return run.Id;
        }

        private async Task<JsonElement> DetailAsync(Guid applicationId)
        {
            using var client = Recruiter();
            using var response = await client.GetAsync($"/applications/{applicationId}", CancellationToken.None);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await ReadAsync(response);
        }

        private async Task<JsonElement> CardAsync(Guid postingId, Guid applicationId)
        {
            using var client = Recruiter();
            using var response = await client.GetAsync($"/job-postings/{postingId}/applications", CancellationToken.None);
            return (await ReadAsync(response)).EnumerateArray().Single(item => item.GetProperty("id").GetString() == applicationId.ToString());
        }

        [Fact]
        public async Task An_application_without_assessment_has_none()
        {
            var seeded = await _seeder.SeedAsync();

            var detail = await DetailAsync(seeded.AttackApplicationId);

            Assert.Equal(JsonValueKind.Null, detail.GetProperty("assessment").ValueKind);
        }

        [Fact]
        public async Task The_detail_carries_the_full_assessment_and_its_run()
        {
            var seeded = await _seeder.SeedAsync();
            await AssessAsync(seeded, seeded.RunId, seeded.AttackApplicationId, 40, "<b>Hidden text</b> found.");

            var assessment = (await DetailAsync(seeded.AttackApplicationId)).GetProperty("assessment");

            Assert.Equal(seeded.RunId.ToString(), assessment.GetProperty("screeningRunId").GetString());
            Assert.Equal(seeded.AttackApplicationId.ToString(), assessment.GetProperty("applicationId").GetString());
            Assert.Equal(AgentRunSeeder.AttackCv, assessment.GetProperty("cvName").GetString());
            Assert.Equal(40, assessment.GetProperty("score").GetInt32());
            Assert.Equal("Hold", assessment.GetProperty("recommendation").GetString());
            Assert.Equal("<b>Hidden text</b> found.", assessment.GetProperty("rationale").GetString());
            Assert.True(assessment.GetProperty("requiresHumanReview").GetBoolean());
            Assert.Contains("HiddenText", assessment.GetProperty("flags").EnumerateArray().Select(flag => flag.GetString()));
            var evidence = assessment.GetProperty("evidence").EnumerateArray().ToList();
            Assert.Equal(2, evidence.Count);
            var mandatory = evidence.Single(row => row.GetProperty("requirementId").GetString() == seeded.MandatoryId.ToString());
            Assert.Equal("C# and .NET", mandatory.GetProperty("requirementDescription").GetString());
            Assert.Equal("Mandatory", mandatory.GetProperty("requirementKind").GetString());
            Assert.Equal("Met", mandatory.GetProperty("level").GetString());
            Assert.False(string.IsNullOrWhiteSpace(mandatory.GetProperty("cvQuote").GetString()));
        }

        [Fact]
        public async Task The_newest_run_wins_and_the_card_shows_the_same_assessment()
        {
            var seeded = await _seeder.SeedAsync();
            await AssessAsync(seeded, seeded.RunId, seeded.StrongApplicationId, 55, "First look.");
            var newer = await StartAnotherRunAsync(seeded, seeded.StrongApplicationId, LaterThanTheSeededRun());
            await AssessAsync(seeded, newer, seeded.StrongApplicationId, 85, "Second look.");

            var assessment = (await DetailAsync(seeded.StrongApplicationId)).GetProperty("assessment");
            var card = (await CardAsync(seeded.PostingId, seeded.StrongApplicationId)).GetProperty("latestAssessment");

            Assert.Equal(newer.ToString(), assessment.GetProperty("screeningRunId").GetString());
            Assert.Equal(85, assessment.GetProperty("score").GetInt32());
            Assert.Equal("Second look.", assessment.GetProperty("rationale").GetString());
            Assert.Equal(card.GetProperty("screeningRunId").GetString(), assessment.GetProperty("screeningRunId").GetString());
            Assert.Equal(card.GetProperty("score").GetInt32(), assessment.GetProperty("score").GetInt32());
        }

        [Fact]
        public async Task Runs_with_the_same_creation_time_are_ordered_by_id()
        {
            var seeded = await _seeder.SeedAsync();
            var createdAt = LaterThanTheSeededRun();
            var first = await StartAnotherRunAsync(seeded, seeded.StrongApplicationId, createdAt);
            var second = await StartAnotherRunAsync(seeded, seeded.StrongApplicationId, createdAt);
            var larger = first.CompareTo(second) > 0 ? first : second;
            var smaller = larger == first ? second : first;
            // The run with the larger id is assessed first, so neither insertion order nor the newest assessment can explain the result.
            await AssessAsync(seeded, larger, seeded.StrongApplicationId, 85, "Larger id.");
            await AssessAsync(seeded, smaller, seeded.StrongApplicationId, 30, "Smaller id.");

            var assessment = (await DetailAsync(seeded.StrongApplicationId)).GetProperty("assessment");
            var card = (await CardAsync(seeded.PostingId, seeded.StrongApplicationId)).GetProperty("latestAssessment");

            Assert.Equal(larger.ToString(), assessment.GetProperty("screeningRunId").GetString());
            Assert.Equal("Larger id.", assessment.GetProperty("rationale").GetString());
            Assert.Equal(larger.ToString(), card.GetProperty("screeningRunId").GetString());
            Assert.Equal(85, card.GetProperty("score").GetInt32());
        }

        [Fact]
        public async Task The_list_stays_light()
        {
            var seeded = await _seeder.SeedAsync();
            await AssessAsync(seeded, seeded.RunId, seeded.StrongApplicationId, 70, "Fits.");

            var card = await CardAsync(seeded.PostingId, seeded.StrongApplicationId);

            Assert.False(card.TryGetProperty("assessment", out _));
            Assert.False(card.GetProperty("latestAssessment").TryGetProperty("rationale", out _));
        }
    }

    public class Deciding(ClippyJobsApiFactory factory) : PipelineEndpointsTests(factory)
    {
        [Fact]
        public async Task The_recruiter_moves_an_application_through_the_pipeline_and_each_step_is_audited()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline move posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();

            using var shortlist = await client.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None);
            using var interviewed = await client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Interviewed" }, CancellationToken.None);
            using var offer = await client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Offer" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NoContent, shortlist.StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, interviewed.StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, offer.StatusCode);
            var audit = Audit(application);
            Assert.Equal(
                ["System", "Recruiter", "Recruiter", "Recruiter"],
                audit.Select(entry => entry.Actor));
            // The app parses these exact strings (audit-action.ts), so a format change must fail here.
            Assert.Equal("JobApplication created", audit[0].Action);
            Assert.Equal("JobApplication.Stage: New → Shortlisted", audit[1].Action);
            Assert.Equal("JobApplication.Stage: Shortlisted → Interviewed", audit[2].Action);
            Assert.Equal("JobApplication.Stage: Interviewed → Offer", audit[3].Action);
        }

        [Fact]
        public async Task A_forbidden_transition_is_409()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline conflict posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();

            using var response = await client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Offer" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("pipeline.transition_not_allowed", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Theory]
        [InlineData("Rejected")]
        [InlineData("Shortlisted")]
        public async Task Moving_to_rejected_or_shortlisted_has_its_own_endpoint(string stage)
        {
            var posting = await CreatePublishedPostingAsync($"Pipeline move {stage} posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();

            using var response = await client.PostAsJsonAsync($"/applications/{application}/move", new { stage }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("pipeline.transition_not_allowed", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task Two_conflicting_decisions_cannot_both_succeed()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline race posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();
            (await client.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None)).Dispose();
            (await client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Interviewed" }, CancellationToken.None)).Dispose();

            var offer = client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Offer" }, CancellationToken.None);
            var reject = client.PostAsJsonAsync($"/applications/{application}/reject", new { reason = "Changed my mind" }, CancellationToken.None);
            using var offerResponse = await offer;
            using var rejectResponse = await reject;

            var statuses = new[] { offerResponse.StatusCode, rejectResponse.StatusCode };
            Assert.Equal(1, statuses.Count(status => status == HttpStatusCode.NoContent));
            var loser = offerResponse.StatusCode == HttpStatusCode.NoContent ? rejectResponse : offerResponse;
            Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
            var code = (await ReadAsync(loser)).GetProperty("code").GetString();
            Assert.True(code is "pipeline.changed_concurrently" or "pipeline.transition_not_allowed", code);
            Assert.Equal(1, Audit(application).Count(entry => entry.Action.Contains("JobApplication.Stage: Interviewed →", StringComparison.Ordinal)));
        }

        [Fact]
        public async Task A_reason_of_1000_characters_is_accepted_and_one_more_is_422()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline reason length posting");
            var longest = await ApplyAsync(posting, StrongCv);
            var tooLong = await ApplyAsync(posting, WeakCv);
            using var client = Recruiter();

            using var accepted = await client.PostAsJsonAsync($"/applications/{longest}/reject", new { reason = new string('a', 1000) }, CancellationToken.None);
            using var rejected = await client.PostAsJsonAsync($"/applications/{tooLong}/reject", new { reason = new string('a', 1001) }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
            Assert.Equal(new string('a', 1000), Audit(longest).Last().Reason);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
            Assert.Equal("pipeline.reason_too_long", (await ReadAsync(rejected)).GetProperty("code").GetString());
            Assert.Single(Audit(tooLong));
        }

        [Fact]
        public async Task An_unknown_stage_in_a_move_is_a_validation_error()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline bad move posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();

            using var response = await client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Bogus" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task Rejecting_stores_the_reason_and_audits_it_with_the_recruiter_as_actor()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline reject posting");
            var application = await ApplyAsync(posting, WeakCv);
            using var client = Recruiter();

            using var response = await client.PostAsJsonAsync($"/applications/{application}/reject", new { reason = "Lacks the mandatory experience" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var entry = Audit(application).Last();
            Assert.Equal("Recruiter", entry.Actor);
            Assert.Contains("JobApplication.Stage: New → Rejected", entry.Action);
            Assert.Equal("Lacks the mandatory experience", entry.Reason);
            using var detail = await client.GetAsync($"/applications/{application}", CancellationToken.None);
            var body = await ReadAsync(detail);
            Assert.Equal("Rejected", body.GetProperty("stage").GetString());
            Assert.Equal("Lacks the mandatory experience", body.GetProperty("rejectionReason").GetString());
            var history = body.GetProperty("history").EnumerateArray().ToList();
            Assert.Equal("Lacks the mandatory experience", history.Last().GetProperty("reason").GetString());
            Assert.Equal("Recruiter", history.Last().GetProperty("actor").GetString());
        }

        [Theory]
        [InlineData("""{ "reason": "" }""")]
        [InlineData("""{ "reason": "   " }""")]
        [InlineData("{}")]
        public async Task Rejecting_without_a_reason_is_422(string body)
        {
            var posting = await CreatePublishedPostingAsync($"Pipeline no reason posting {Guid.NewGuid():N}");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();
            using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

            using var response = await client.PostAsync($"/applications/{application}/reject", content, CancellationToken.None);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("pipeline.reason_required", (await ReadAsync(response)).GetProperty("code").GetString());
            Assert.Single(Audit(application));
        }

        [Fact]
        public async Task A_rejected_application_cannot_change_again()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline terminal posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();
            (await client.PostAsJsonAsync($"/applications/{application}/reject", new { reason = "Not a fit" }, CancellationToken.None)).Dispose();

            using var shortlist = await client.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None);
            using var reject = await client.PostAsJsonAsync($"/applications/{application}/reject", new { reason = "Again" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Conflict, shortlist.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, reject.StatusCode);
        }
    }

    public class SteppingBack(ClippyJobsApiFactory factory) : PipelineEndpointsTests(factory)
    {
        private readonly AgentRunSeeder _seeder = new(factory);

        private async Task<JsonElement> DetailAsync(string applicationId)
        {
            using var client = Recruiter();
            using var response = await client.GetAsync($"/applications/{applicationId}", CancellationToken.None);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await ReadAsync(response);
        }

        private async Task<JsonElement> CardAsync(string postingId, string applicationId)
        {
            using var client = Recruiter();
            using var response = await client.GetAsync($"/job-postings/{postingId}/applications", CancellationToken.None);
            return (await ReadAsync(response)).EnumerateArray().Single(item => item.GetProperty("id").GetString() == applicationId);
        }

        private async Task<string> ShortlistedAsync(string postingId, string cvName = StrongCv)
        {
            var application = await ApplyAsync(postingId, cvName);
            using var client = Recruiter();
            using var response = await client.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            return application;
        }

        [Fact]
        public async Task A_hand_shortlisted_application_without_assessment_goes_back_to_new_and_is_audited_without_reason()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline unshortlist new posting");
            var application = await ShortlistedAsync(posting);
            using var client = Recruiter();

            using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            using var response = await client.PostAsync($"/applications/{application}/unshortlist", content, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var detail = await DetailAsync(application);
            Assert.Equal("New", detail.GetProperty("stage").GetString());
            Assert.False(detail.GetProperty("hasAssessment").GetBoolean());
            Assert.False((await CardAsync(posting, application)).GetProperty("hasAssessment").GetBoolean());
            var entry = Audit(application).Last();
            Assert.Equal("Recruiter", entry.Actor);
            // The app parses this exact string (audit-action.ts).
            Assert.Equal("JobApplication.Stage: Shortlisted → New", entry.Action);
            Assert.Null(entry.Reason);
        }

        [Fact]
        public async Task An_assessed_application_goes_back_to_assessed_and_the_reason_is_audited()
        {
            var seeded = await _seeder.SeedAsync();
            await AssessAsync(seeded, seeded.RunId, seeded.StrongApplicationId, 80, "Fits.");
            var application = seeded.StrongApplicationId.ToString();
            var posting = seeded.PostingId.ToString();
            using var client = Recruiter();
            (await client.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None)).Dispose();
            Assert.True((await CardAsync(posting, application)).GetProperty("hasAssessment").GetBoolean());

            using var response = await client.PostAsJsonAsync($"/applications/{application}/unshortlist", new { reason = "  Shortlisted by mistake " }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var detail = await DetailAsync(application);
            Assert.Equal("Assessed", detail.GetProperty("stage").GetString());
            Assert.True(detail.GetProperty("hasAssessment").GetBoolean());
            Assert.Equal(JsonValueKind.Null, detail.GetProperty("rejectionReason").ValueKind);
            var history = detail.GetProperty("history").EnumerateArray().Last();
            Assert.Equal("Recruiter", history.GetProperty("actor").GetString());
            Assert.Equal("JobApplication.Stage: Shortlisted → Assessed", history.GetProperty("action").GetString());
            Assert.Equal("Shortlisted by mistake", history.GetProperty("reason").GetString());
            var card = await CardAsync(posting, application);
            Assert.Equal("Assessed", card.GetProperty("stage").GetString());
            Assert.True(card.GetProperty("hasAssessment").GetBoolean());
        }

        [Fact]
        public async Task The_reason_of_the_step_back_does_not_follow_later_changes()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline unshortlist reason posting");
            var application = await ShortlistedAsync(posting);
            using var client = Recruiter();
            (await client.PostAsJsonAsync($"/applications/{application}/unshortlist", new { reason = "Wait for the budget" }, CancellationToken.None)).Dispose();

            using var again = await client.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None);
            using var rejected = await client.PostAsJsonAsync($"/applications/{application}/reject", new { reason = "Not a fit" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
            var audit = Audit(application).Skip(1).ToList();
            Assert.Equal([null, "Wait for the budget", null, "Not a fit"], audit.Select(entry => entry.Reason));
            Assert.Equal("JobApplication.Stage: Shortlisted → New", audit[1].Action);
            Assert.Equal("JobApplication.Stage: New → Shortlisted", audit[2].Action);
            Assert.Contains("JobApplication.Stage: Shortlisted → Rejected", audit[3].Action);
        }

        [Fact]
        public async Task A_stepped_back_new_application_is_eligible_for_screening_again()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline unshortlist eligible posting");
            var application = await ShortlistedAsync(posting);
            using var client = Recruiter();
            using var before = await client.GetAsync($"/job-postings/{posting}/screening-eligible-count", CancellationToken.None);

            (await client.PostAsJsonAsync($"/applications/{application}/unshortlist", new { }, CancellationToken.None)).Dispose();
            using var after = await client.GetAsync($"/job-postings/{posting}/screening-eligible-count", CancellationToken.None);

            Assert.Equal(0, (await ReadAsync(before)).GetProperty("count").GetInt32());
            Assert.Equal(1, (await ReadAsync(after)).GetProperty("count").GetInt32());
        }

        [Theory]
        [InlineData("New")]
        [InlineData("Interviewed")]
        [InlineData("Rejected")]
        public async Task No_other_stage_can_be_stepped_back(string stage)
        {
            var posting = await CreatePublishedPostingAsync($"Pipeline unshortlist {stage} posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var client = Recruiter();
            if (stage == "Interviewed")
            {
                (await client.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None)).Dispose();
                (await client.PostAsJsonAsync($"/applications/{application}/move", new { stage }, CancellationToken.None)).Dispose();
            }
            else if (stage == "Rejected")
            {
                (await client.PostAsJsonAsync($"/applications/{application}/reject", new { reason = "Not a fit" }, CancellationToken.None)).Dispose();
            }

            var auditBefore = Audit(application).Count;

            using var response = await client.PostAsJsonAsync($"/applications/{application}/unshortlist", new { reason = "Undo" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("pipeline.transition_not_allowed", (await ReadAsync(response)).GetProperty("code").GetString());
            Assert.Equal(stage, (await DetailAsync(application)).GetProperty("stage").GetString());
            Assert.Equal(auditBefore, Audit(application).Count);
        }

        [Fact]
        public async Task Moving_to_new_or_assessed_is_not_a_way_back()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline unshortlist move posting");
            var application = await ShortlistedAsync(posting);
            using var client = Recruiter();

            using var toNew = await client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "New" }, CancellationToken.None);
            using var toAssessed = await client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Assessed" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Conflict, toNew.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, toAssessed.StatusCode);
            Assert.Equal("Shortlisted", (await DetailAsync(application)).GetProperty("stage").GetString());
        }

        [Fact]
        public async Task An_unknown_application_is_404()
        {
            using var client = Recruiter();

            using var response = await client.PostAsJsonAsync($"/applications/{Guid.NewGuid()}/unshortlist", new { }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("pipeline.application_not_found", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task A_reason_of_1000_characters_is_accepted_and_one_more_is_422()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline unshortlist reason length posting");
            var longest = await ShortlistedAsync(posting, StrongCv);
            var tooLong = await ShortlistedAsync(posting, WeakCv);
            using var client = Recruiter();

            using var accepted = await client.PostAsJsonAsync($"/applications/{longest}/unshortlist", new { reason = new string('a', 1000) }, CancellationToken.None);
            using var refused = await client.PostAsJsonAsync($"/applications/{tooLong}/unshortlist", new { reason = new string('a', 1001) }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
            Assert.Equal(new string('a', 1000), Audit(longest).Last().Reason);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
            Assert.Equal("pipeline.reason_too_long", (await ReadAsync(refused)).GetProperty("code").GetString());
            Assert.Equal("Shortlisted", (await DetailAsync(tooLong)).GetProperty("stage").GetString());
        }

        [Fact]
        public async Task A_step_back_and_a_move_at_the_same_time_cannot_both_succeed()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline unshortlist race posting");
            var application = await ShortlistedAsync(posting);
            using var client = Recruiter();

            var back = client.PostAsJsonAsync($"/applications/{application}/unshortlist", new { reason = "Undo" }, CancellationToken.None);
            var move = client.PostAsJsonAsync($"/applications/{application}/move", new { stage = "Interviewed" }, CancellationToken.None);
            using var backResponse = await back;
            using var moveResponse = await move;

            var statuses = new[] { backResponse.StatusCode, moveResponse.StatusCode };
            Assert.Equal(1, statuses.Count(status => status == HttpStatusCode.NoContent));
            var loser = backResponse.StatusCode == HttpStatusCode.NoContent ? moveResponse : backResponse;
            Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
            var code = (await ReadAsync(loser)).GetProperty("code").GetString();
            Assert.True(code is "pipeline.changed_concurrently" or "pipeline.transition_not_allowed", code);
            Assert.Equal(1, Audit(application).Count(entry => entry.Action.Contains("JobApplication.Stage: Shortlisted →", StringComparison.Ordinal)));
        }
    }

    public class Authorisation(ClippyJobsApiFactory factory) : PipelineEndpointsTests(factory)
    {
        [Fact]
        public async Task An_agent_token_cannot_reject_and_nothing_changes()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline agent posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var agent = Factory.CreateAuthenticatedClient([PolicyNames.Agent]);

            using var response = await agent.PostAsJsonAsync($"/applications/{application}/reject", new { reason = "Because" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Single(Audit(application));
        }

        [Fact]
        public async Task An_agent_token_cannot_step_back_and_nothing_changes()
        {
            var posting = await CreatePublishedPostingAsync("Pipeline agent unshortlist posting");
            var application = await ApplyAsync(posting, StrongCv);
            using var recruiter = Recruiter();
            (await recruiter.PostAsync($"/applications/{application}/shortlist", content: null, CancellationToken.None)).Dispose();
            using var agent = Agent();

            using var response = await agent.PostAsJsonAsync($"/applications/{application}/unshortlist", new { reason = "Because" }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(2, Audit(application).Count);
        }

        public static TheoryData<string, string> Endpoints => new()
        {
            { "GET", "/job-postings/{posting}/applications" },
            { "GET", "/applications/{application}" },
            { "GET", "/applications/{application}/cv" },
            { "POST", "/applications/{application}/shortlist" },
            { "POST", "/applications/{application}/move" },
            { "POST", "/applications/{application}/reject" },
            { "POST", "/applications/{application}/unshortlist" },
        };

        [Theory]
        [MemberData(nameof(Endpoints))]
        public async Task Every_endpoint_requires_the_recruiter_policy(string method, string template)
        {
            var path = template.Replace("{posting}", Guid.NewGuid().ToString()).Replace("{application}", Guid.NewGuid().ToString());
            using var anonymous = Factory.CreateClient();
            using var agent = Factory.CreateAuthenticatedClient([PolicyNames.Agent]);

            using var withoutToken = await anonymous.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), CancellationToken.None);
            using var withAgent = await agent.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), CancellationToken.None);

            Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, withAgent.StatusCode);
        }
    }
}
