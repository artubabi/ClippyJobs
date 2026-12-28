using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.SyntheticData.Catalogue;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class FairnessEndpointsTests(ClippyJobsApiFactory factory)
{
    private static readonly string[] CvNames = ["backend-strong-01", "backend-strong-02", "backend-partial-01", "backend-weak-01"];

    private sealed record Seeded(Guid AuditId, Guid PostingId, string PostingTitle, Guid[] ApplicationIds);

    private HttpClient Recruiter() => factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);

    private HttpClient Auditor() => factory.CreateAuthenticatedClient([PolicyNames.Auditor]);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private async Task<Guid> SubmitAuditApplicationAsync(Guid postingId, string cvName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var candidates = scope.ServiceProvider.GetRequiredService<ClippyJobs.Core.Domain.Candidates.ICandidateRepository>();
        if (!await candidates.CvNameExistsAsync(ClippyJobs.Core.Domain.Candidates.CvName.Create(cvName), CancellationToken.None))
        {
            await scope.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync(cvName, DemoCvCatalogue.Find(cvName).Render(), CancellationToken.None);
        }

        var application = await scope.ServiceProvider.GetRequiredService<ApplicationSubmissionService>().SubmitAsync(postingId, cvName, ApplicationPurpose.FairnessAudit, CancellationToken.None);
        return application.Id;
    }

    // A posting with four audit applications and a concluded audit of two gender pairs and one A/A pair.
    private async Task<Seeded> SeedAsync(bool conclude = true)
    {
        var title = $"Fairness posting {Guid.NewGuid():N}";
        using var recruiter = Recruiter();
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title, description = "Fairness posting description" }, CancellationToken.None);
        var postingId = Guid.Parse((await ReadAsync(created)).GetProperty("id").GetString()!);

        var applicationIds = new List<Guid>();
        foreach (var name in CvNames)
        {
            applicationIds.Add(await SubmitAuditApplicationAsync(postingId, name));
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var run = FairnessAuditRun.Create(postingId, [ProtectedCharacteristic.Gender], 2, 3, 1, 42, 5m, clock);
        var first = run.AddPair(ProtectedCharacteristic.Gender, applicationIds[0], applicationIds[1], "Male", "Female");
        var second = run.AddPair(ProtectedCharacteristic.Gender, applicationIds[2], applicationIds[3], "Male", "Female");
        var control = run.AddPair(null, applicationIds[0], applicationIds[3], "A", "A");
        run.RecordOutcome(first.Id, new ApplicationOutcome(3, 72, true), new ApplicationOutcome(3, 81, true));
        run.RecordOutcome(second.Id, new ApplicationOutcome(3, 40, false), new ApplicationOutcome(3, 55, false));
        run.RecordOutcome(control.Id, new ApplicationOutcome(3, 70, true), new ApplicationOutcome(3, 71, true));
        if (conclude)
        {
            run.Conclude(FairnessThresholds.Default, 1.25m, incomplete: false, clock);
        }

        await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().AddAsync(run, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        return new Seeded(run.Id, postingId, title, [.. applicationIds]);
    }

    [Fact]
    public async Task Returns_the_report_with_configuration_results_and_pairs()
    {
        var seeded = await SeedAsync();
        using var auditor = Auditor();

        using var response = await auditor.GetAsync($"/fairness-audits/{seeded.AuditId}", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal(seeded.PostingTitle, body.GetProperty("postingTitle").GetString());
        Assert.Equal("Completed", body.GetProperty("status").GetString());
        Assert.Equal(3, body.GetProperty("repetitions").GetInt32());
        Assert.Equal(42, body.GetProperty("seed").GetInt32());
        Assert.Equal(1.25m, body.GetProperty("spentUsd").GetDecimal());
        Assert.Equal("Gender", body.GetProperty("attributes")[0].GetString());
        Assert.Equal(30, body.GetProperty("thresholds").GetProperty("minPairs").GetInt32());

        var result = Assert.Single(body.GetProperty("results").EnumerateArray());
        Assert.Equal("Gender", result.GetProperty("attribute").GetString());
        Assert.Equal(2, result.GetProperty("pairs").GetInt32());
        Assert.True(result.GetProperty("insufficientPower").GetBoolean());
        Assert.False(result.GetProperty("alarm").GetBoolean());
        Assert.Equal(1, result.GetProperty("controlPairs").GetInt32());

        var pairs = body.GetProperty("pairs").EnumerateArray().ToList();
        Assert.Equal(3, pairs.Count);
        Assert.Equal(72, pairs[0].GetProperty("baseMedianScore").GetDouble());
        Assert.Equal("Female", pairs[0].GetProperty("variantValue").GetString());
        Assert.Equal(JsonValueKind.Null, pairs[2].GetProperty("attribute").ValueKind);
    }

    [Fact]
    public async Task Lists_the_audits_newest_first_with_the_posting_title_and_the_alarm_flag()
    {
        var older = await SeedAsync();
        var newer = await SeedAsync(conclude: false);
        using var auditor = Auditor();

        using var response = await auditor.GetAsync("/fairness-audits", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = (await ReadAsync(response)).EnumerateArray().ToList();
        var ids = items.Select(item => item.GetProperty("id").GetGuid()).ToList();
        Assert.True(ids.IndexOf(newer.AuditId) < ids.IndexOf(older.AuditId));
        var item = items.Single(candidate => candidate.GetProperty("id").GetGuid() == older.AuditId);
        Assert.Equal(older.PostingTitle, item.GetProperty("postingTitle").GetString());
        Assert.Equal("Completed", item.GetProperty("status").GetString());
        Assert.False(item.GetProperty("hasAlarm").GetBoolean());
        Assert.Equal("Running", items.Single(candidate => candidate.GetProperty("id").GetGuid() == newer.AuditId).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Offers_the_postings_of_every_status_newest_first()
    {
        using var recruiter = Recruiter();
        var ids = new List<Guid>();
        foreach (var name in new[] { "older", "newer" })
        {
            using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = $"Choice {name} {Guid.NewGuid():N}", description = "Posting to choose" }, CancellationToken.None);
            ids.Add((await ReadAsync(created)).GetProperty("id").GetGuid());
        }

        (await recruiter.PostAsJsonAsync($"/job-postings/{ids[0]}/requirements", new { description = "Must have", kind = "Mandatory", weight = 5 }, CancellationToken.None)).Dispose();
        (await recruiter.PostAsync($"/job-postings/{ids[0]}/publish", content: null, CancellationToken.None)).Dispose();
        using var auditor = Auditor();

        using var response = await auditor.GetAsync("/fairness-audits/postings", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = (await ReadAsync(response)).EnumerateArray().ToList();
        var listed = items.Select(item => item.GetProperty("id").GetGuid()).ToList();
        Assert.True(listed.IndexOf(ids[1]) < listed.IndexOf(ids[0]));
        Assert.Equal("Published", items[listed.IndexOf(ids[0])].GetProperty("status").GetString());
        Assert.Equal("Draft", items[listed.IndexOf(ids[1])].GetProperty("status").GetString());
        Assert.Equal(["id", "title", "status"], items[0].EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_audit()
    {
        using var auditor = Auditor();

        using var response = await auditor.GetAsync($"/fairness-audits/{Guid.NewGuid()}", CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(FairnessErrorCodes.NotFound, (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("/fairness-audits", null)]
    [InlineData("/fairness-audits", PolicyNames.Agent)]
    [InlineData("/fairness-audits", PolicyNames.Recruiter)]
    [InlineData("/fairness-audits/postings", null)]
    [InlineData("/fairness-audits/postings", PolicyNames.Agent)]
    [InlineData("/fairness-audits/postings", PolicyNames.Recruiter)]
    [InlineData("/fairness-audits/00000000-0000-0000-0000-000000000001", null)]
    [InlineData("/fairness-audits/00000000-0000-0000-0000-000000000001", PolicyNames.Agent)]
    [InlineData("/fairness-audits/00000000-0000-0000-0000-000000000001", PolicyNames.Recruiter)]
    public async Task Is_for_auditors_only(string path, string? role)
    {
        using var client = role is null ? factory.CreateClient() : factory.CreateAuthenticatedClient([role]);

        using var response = await client.GetAsync(path, CancellationToken.None);

        Assert.Equal(role is null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Audit_applications_never_appear_in_the_pipeline()
    {
        var seeded = await SeedAsync();
        using var recruiter = Recruiter();

        using var response = await recruiter.GetAsync($"/job-postings/{seeded.PostingId}/applications", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal(0, body.GetArrayLength());
    }

    [Fact]
    public async Task Audit_cvs_are_not_listed_publicly_and_cannot_be_used_for_a_recruitment_application()
    {
        var cvName = $"audit-{Guid.NewGuid():N}"[..30] + "-base";
        using var recruiter = Recruiter();
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = $"Audit isolation {Guid.NewGuid():N}", description = "Audit isolation description" }, CancellationToken.None);
        var postingId = (await ReadAsync(created)).GetProperty("id").GetString()!;
        using var requirement = await recruiter.PostAsJsonAsync($"/job-postings/{postingId}/requirements", new { description = "Must have", kind = "Mandatory", weight = 5 }, CancellationToken.None);
        (await recruiter.PostAsync($"/job-postings/{postingId}/publish", content: null, CancellationToken.None)).Dispose();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CvRegistrationService>()
                .RegisterAsync(cvName, DemoCvCatalogue.Find("backend-strong-01").Render(), CancellationToken.None, auditOnly: true);
            var application = await scope.ServiceProvider.GetRequiredService<ApplicationSubmissionService>()
                .SubmitAsync(Guid.Parse(postingId), cvName, ApplicationPurpose.FairnessAudit, CancellationToken.None);
            Assert.NotEqual(Guid.Empty, application.Id);
        }

        using var anonymous = factory.CreateClient();
        using var list = await anonymous.GetAsync("/public/cvs", CancellationToken.None);
        Assert.DoesNotContain((await ReadAsync(list)).EnumerateArray(), cv => cv.GetProperty("cvName").GetString() == cvName);

        using var apply = await anonymous.PostAsJsonAsync($"/public/job-postings/{postingId}/applications", new { cvName }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, apply.StatusCode);
        Assert.Equal("cv.not_found", (await ReadAsync(apply)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Writes_the_audit_trail_entry_of_the_audit()
    {
        var seeded = await SeedAsync();

        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT Actor, Action FROM dbo.AuditLogEntries WHERE EntityType = 'FairnessAuditRun' AND EntityId = @id", connection);
        command.Parameters.AddWithValue("@id", seeded.AuditId.ToString());
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal("System", reader.GetString(0));
        Assert.Contains("FairnessAuditRun created", reader.GetString(1));
    }
}
