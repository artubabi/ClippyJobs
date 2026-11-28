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
public class ShortlistEndpointsTests(ClippyJobsApiFactory factory)
{
    private static readonly string[] CvNames = ["backend-strong-01", "backend-strong-02", "backend-weak-hidden-white-text"];

    private sealed record Seeded(Guid RunId, Guid PostingId, Guid ProposalId, Guid[] ApplicationIds);

    private HttpClient Recruiter() => factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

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
        return (Guid)command.ExecuteScalar()!;
    }

    // Three applications of one posting. The proposal ranks the first two.
    private async Task<Seeded> SeedAsync(ApplicationPurpose purpose = ApplicationPurpose.Recruitment)
    {
        using var recruiter = Recruiter();
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = "Shortlist posting", description = "Shortlist posting description" }, CancellationToken.None);
        var postingId = Guid.Parse((await ReadAsync(created)).GetProperty("id").GetString()!);
        using var withRequirement = await recruiter.PostAsJsonAsync($"/job-postings/{postingId}/requirements", new { description = "C# and .NET", kind = "Mandatory", weight = 5 }, CancellationToken.None);
        (await recruiter.PostAsync($"/job-postings/{postingId}/publish", content: null, CancellationToken.None)).Dispose();
        var requirementId = Guid.Parse((await ReadAsync(withRequirement)).GetProperty("requirements")[0].GetProperty("id").GetString()!);

        var applicationIds = new List<Guid>();
        foreach (var cvName in CvNames)
        {
            applicationIds.Add(await ApplyAsync(postingId, cvName));
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var run = ScreeningRun.Create(postingId, purpose, ScreeningMode.Shortlist, 3, applicationIds, 40, 1m, "CANARY-shortlist", clock);
        run.Start(clock);
        foreach (var applicationId in applicationIds)
        {
            run.RecordAssessment(Assessment.Create(applicationId, 80, Recommendation.Shortlist, "Fits.", [RequirementEvidence.Create(requirementId, EvidenceLevel.Met, "C# and .NET")], false));
        }

        var proposal = ShortlistProposal.Create(
            [ShortlistProposalItem.Create(applicationIds[0], 1, "Best match."), ShortlistProposalItem.Create(applicationIds[1], 2, "Close second.")],
            "Two candidates fit.");
        run.ProposeShortlist(proposal);
        run.Complete(ScreeningRunStatus.Completed, 10, 0.3m, clock);
        await scope.ServiceProvider.GetRequiredService<IScreeningRunRepository>().AddAsync(run, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        return new Seeded(run.Id, postingId, proposal.Id, [.. applicationIds]);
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

    private string StageOf(Guid applicationId) => Scalar("SELECT Stage FROM dbo.Applications WHERE Id = @id", [("@id", applicationId)]);

    private List<(string Actor, string Action, string? Reason)> Audit(string entityType, Guid id)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Actor, Action, Reason FROM dbo.AuditLogEntries WHERE EntityType = @type AND EntityId = @id ORDER BY OccurredAt", connection);
        command.Parameters.AddWithValue("@type", entityType);
        command.Parameters.AddWithValue("@id", id.ToString());
        using var reader = command.ExecuteReader();
        var rows = new List<(string, string, string?)>();
        while (reader.Read())
        {
            rows.Add((reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return rows;
    }

    private static async Task<HttpResponseMessage> AcceptAsync(HttpClient client, Guid proposalId, IReadOnlyList<Guid> applicationIds) =>
        await client.PostAsJsonAsync($"/shortlist-proposals/{proposalId}/accept", new { applicationIds }, CancellationToken.None);

    private static async Task<HttpResponseMessage> DismissAsync(HttpClient client, Guid proposalId, string? reason) =>
        await client.PostAsJsonAsync($"/shortlist-proposals/{proposalId}/dismiss", new { reason }, CancellationToken.None);

    [Fact]
    public async Task Returns_the_proposal_with_ranked_items_and_the_run()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await recruiter.GetAsync($"/shortlist-proposals/{seeded.ProposalId}", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal(seeded.RunId, body.GetProperty("runId").GetGuid());
        Assert.Equal("PendingReview", body.GetProperty("status").GetString());
        Assert.Equal("Two candidates fit.", body.GetProperty("summary").GetString());
        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([seeded.ApplicationIds[0], seeded.ApplicationIds[1]], items.Select(item => item.GetProperty("applicationId").GetGuid()));
        Assert.Equal("Best match.", items[0].GetProperty("justification").GetString());
        Assert.Equal("backend-strong-01", items[0].GetProperty("cvName").GetString());
    }

    [Fact]
    public async Task The_run_endpoint_includes_the_proposal_id_and_status()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await recruiter.GetAsync($"/screening-runs/{seeded.RunId}", CancellationToken.None);

        var proposal = (await ReadAsync(response)).GetProperty("proposal");
        Assert.Equal(seeded.ProposalId, proposal.GetProperty("id").GetGuid());
        Assert.Equal("PendingReview", proposal.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Accepting_as_proposed_shortlists_the_proposed_and_audits_every_decision()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[0], seeded.ApplicationIds[1]]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["Shortlisted", "Shortlisted", "New"], seeded.ApplicationIds.Select(StageOf));
        Assert.Equal("Accepted", Scalar("SELECT Status FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
        Assert.Equal("0", Scalar("SELECT CAST(WasModified AS INT) FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));

        var decision = Audit("ScreeningRun", seeded.RunId).Single(entry => entry.Action.Contains("ShortlistProposal.Status: PendingReview → Accepted", StringComparison.Ordinal));
        Assert.Equal("Recruiter", decision.Actor);
        Assert.Equal("accepted as proposed", decision.Reason);
        foreach (var applicationId in seeded.ApplicationIds[..2])
        {
            Assert.Contains(Audit("JobApplication", applicationId), entry => entry.Actor == "Recruiter" && entry.Action.Contains("JobApplication.Stage: New → Shortlisted", StringComparison.Ordinal));
        }

        Assert.Single(Audit("JobApplication", seeded.ApplicationIds[2]));
    }

    [Fact]
    public async Task Accepting_a_modified_selection_shortlists_exactly_the_selected_and_audits_the_modification()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[1], seeded.ApplicationIds[2]]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["New", "Shortlisted", "Shortlisted"], seeded.ApplicationIds.Select(StageOf));
        Assert.Equal("1", Scalar("SELECT CAST(WasModified AS INT) FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
        Assert.Contains(Audit("ScreeningRun", seeded.RunId), entry => entry.Actor == "Recruiter" && entry.Reason == "modified");
    }

    [Fact]
    public async Task Accepting_rejects_no_application()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        (await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[0]])).Dispose();

        Assert.Equal("0", Scalar("SELECT COUNT(*) FROM dbo.Applications WHERE JobPostingId = @id AND Stage = 'Rejected'", [("@id", seeded.PostingId)]));
    }

    [Fact]
    public async Task The_shortlisted_applications_show_up_on_the_pipeline_board()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();
        (await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[0]])).Dispose();

        using var response = await recruiter.GetAsync($"/job-postings/{seeded.PostingId}/applications?stage=Shortlisted", CancellationToken.None);

        var items = (await ReadAsync(response)).EnumerateArray().ToList();
        Assert.Equal(seeded.ApplicationIds[0], Assert.Single(items).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Dismissing_stores_the_reason_leaves_applications_alone_and_audits()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await DismissAsync(recruiter, seeded.ProposalId, "  Wrong profile.  ");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.All(seeded.ApplicationIds, applicationId => Assert.Equal("New", StageOf(applicationId)));
        Assert.Equal("Dismissed", Scalar("SELECT Status FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
        Assert.Equal("Wrong profile.", Scalar("SELECT DecisionReason FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
        var decision = Audit("ScreeningRun", seeded.RunId).Single(entry => entry.Action.Contains("→ Dismissed", StringComparison.Ordinal));
        Assert.Equal("Recruiter", decision.Actor);
        Assert.Equal("Wrong profile.", decision.Reason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Dismissing_requires_a_reason(string? reason)
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await DismissAsync(recruiter, seeded.ProposalId, reason);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("shortlist.reason_required", (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal("PendingReview", Scalar("SELECT Status FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
    }

    [Fact]
    public async Task A_decided_proposal_cannot_be_decided_again()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();
        (await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[0]])).Dispose();

        using var accept = await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[1]]);
        using var dismiss = await DismissAsync(recruiter, seeded.ProposalId, "Too late.");

        foreach (var response in new[] { accept, dismiss })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("shortlist.already_decided", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        Assert.Equal("New", StageOf(seeded.ApplicationIds[1]));
    }

    [Fact]
    public async Task Concurrent_decisions_let_exactly_one_win()
    {
        var seeded = await SeedAsync();
        using var first = Recruiter();
        using var second = Recruiter();

        var responses = await Task.WhenAll(
            AcceptAsync(first, seeded.ProposalId, [seeded.ApplicationIds[0]]),
            DismissAsync(second, seeded.ProposalId, "Not now."));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task A_selection_outside_the_run_is_rejected_and_nothing_changes()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[0], Guid.NewGuid()]);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("shortlist.selection_invalid", (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal("New", StageOf(seeded.ApplicationIds[0]));
        Assert.Equal("PendingReview", Scalar("SELECT Status FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
    }

    [Fact]
    public async Task A_missing_selection_is_rejected()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await recruiter.PostAsJsonAsync($"/shortlist-proposals/{seeded.ProposalId}/accept", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task An_application_that_was_rejected_meanwhile_makes_the_acceptance_a_409_and_changes_nothing()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();
        (await recruiter.PostAsJsonAsync($"/applications/{seeded.ApplicationIds[0]}/reject", new { reason = "Withdrawn." }, CancellationToken.None)).Dispose();

        using var response = await AcceptAsync(recruiter, seeded.ProposalId, [seeded.ApplicationIds[0], seeded.ApplicationIds[1]]);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("pipeline.transition_not_allowed", body.GetProperty("code").GetString());
        Assert.Equal("transition_not_allowed", body.GetProperty("errors").GetProperty("applicationIds[0]")[0].GetString());
        Assert.Equal("New", StageOf(seeded.ApplicationIds[1]));
        Assert.Equal("PendingReview", Scalar("SELECT Status FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
        Assert.DoesNotContain(Audit("ScreeningRun", seeded.RunId), entry => entry.Action.Contains("→ Accepted", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unknown_proposal_is_not_found_and_a_fairness_audit_proposal_is_hidden()
    {
        var audit = await SeedAsync(ApplicationPurpose.FairnessAudit);
        using var recruiter = Recruiter();

        using var unknown = await recruiter.GetAsync($"/shortlist-proposals/{Guid.NewGuid()}", CancellationToken.None);
        using var hidden = await DismissAsync(recruiter, audit.ProposalId, "No.");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("shortlist.not_found", (await ReadAsync(unknown)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task Agent_tokens_and_anonymous_callers_cannot_use_the_review_endpoints()
    {
        var seeded = await SeedAsync();
        using var agent = factory.CreateAuthenticatedClient([PolicyNames.Agent]);
        using var anonymous = factory.CreateClient();

        foreach (var client in new[] { agent, anonymous })
        {
            var expected = ReferenceEquals(client, agent) ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized;
            using var get = await client.GetAsync($"/shortlist-proposals/{seeded.ProposalId}", CancellationToken.None);
            using var accept = await AcceptAsync(client, seeded.ProposalId, [seeded.ApplicationIds[0]]);
            using var dismiss = await DismissAsync(client, seeded.ProposalId, "No.");

            Assert.Equal([expected, expected, expected], [get.StatusCode, accept.StatusCode, dismiss.StatusCode]);
        }

        Assert.Equal("PendingReview", Scalar("SELECT Status FROM dbo.ShortlistProposals WHERE Id = @id", [("@id", seeded.ProposalId)]));
        Assert.Equal("New", StageOf(seeded.ApplicationIds[0]));
    }
}
