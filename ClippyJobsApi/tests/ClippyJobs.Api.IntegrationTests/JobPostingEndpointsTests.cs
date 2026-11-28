using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using Microsoft.Data.SqlClient;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class JobPostingEndpointsTests(ClippyJobsApiFactory factory)
{
    private HttpClient Recruiter() => factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private static async Task<JsonElement> CreateAsync(HttpClient client, string title = "Backend developer")
    {
        using var response = await client.PostAsJsonAsync("/job-postings", new { title, description = "Build the API." }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> AddRequirementAsync(HttpClient client, string id, string description, string kind, int weight)
    {
        using var response = await client.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description, kind, weight }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string path)
    {
        using var response = await client.PostAsync(path, content: null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("correlationId").GetString()));
        return problem;
    }

    private List<(string Actor, string Action, string? CorrelationId)> AuditEntries(string postingId)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand(
            "SELECT Actor, Action, CorrelationId FROM dbo.AuditLogEntries WHERE EntityType = 'JobPosting' AND EntityId = @id ORDER BY OccurredAt, Id",
            connection);
        command.Parameters.AddWithValue("@id", postingId);
        using var reader = command.ExecuteReader();
        var entries = new List<(string, string, string?)>();
        while (reader.Read())
        {
            entries.Add((reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return entries;
    }

    [Fact]
    public async Task Full_flow_create_add_requirements_publish_and_close()
    {
        using var client = Recruiter();

        var created = await CreateAsync(client);
        var id = created.GetProperty("id").GetString()!;
        Assert.Equal("Draft", created.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("publishedAt").ValueKind);
        Assert.Equal(0, created.GetProperty("requirements").GetArrayLength());

        await AddRequirementAsync(client, id, "C# and .NET", "Mandatory", 5);
        var withRequirements = await AddRequirementAsync(client, id, "SQL", "NiceToHave", 2);
        var requirements = withRequirements.GetProperty("requirements").EnumerateArray().ToList();
        Assert.Equal(["C# and .NET", "SQL"], requirements.Select(r => r.GetProperty("description").GetString()));
        Assert.Equal(["Mandatory", "NiceToHave"], requirements.Select(r => r.GetProperty("kind").GetString()));
        Assert.Equal([5, 2], requirements.Select(r => r.GetProperty("weight").GetInt32()));

        var published = await PostAsync(client, $"/job-postings/{id}/publish");
        Assert.Equal("Published", published.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, published.GetProperty("publishedAt").ValueKind);

        var closed = await PostAsync(client, $"/job-postings/{id}/close");
        Assert.Equal("Closed", closed.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, closed.GetProperty("closedAt").ValueKind);

        var reloaded = await ReadAsync(await client.GetAsync($"/job-postings/{id}", CancellationToken.None));
        Assert.Equal("Closed", reloaded.GetProperty("status").GetString());
        Assert.Equal(2, reloaded.GetProperty("requirements").GetArrayLength());
    }

    [Fact]
    public async Task Create_returns_201_with_a_location_header()
    {
        using var client = Recruiter();

        using var response = await client.PostAsJsonAsync("/job-postings", new { title = "Title", description = "Text" }, CancellationToken.None);

        var posting = await ReadAsync(response);
        Assert.Equal($"/job-postings/{posting.GetProperty("id").GetString()}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Update_changes_the_texts()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;

        using var response = await client.PutAsJsonAsync($"/job-postings/{id}", new { title = "New title", description = "New text" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var posting = await ReadAsync(response);
        Assert.Equal("New title", posting.GetProperty("title").GetString());
        Assert.Equal("New text", posting.GetProperty("description").GetString());
    }

    [Fact]
    public async Task Remove_requirement_returns_the_posting_without_it()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        var posting = await AddRequirementAsync(client, id, "SQL", "NiceToHave", 2);
        var requirementId = posting.GetProperty("requirements")[0].GetProperty("id").GetString();

        using var response = await client.DeleteAsync($"/job-postings/{id}/requirements/{requirementId}", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await ReadAsync(response)).GetProperty("requirements").GetArrayLength());
    }

    [Fact]
    public async Task List_returns_summaries_newest_first_and_filters_by_status()
    {
        using var client = Recruiter();
        var draft = await CreateAsync(client, "Listed draft");
        var toPublish = await CreateAsync(client, "Listed published");
        var publishId = toPublish.GetProperty("id").GetString()!;
        await AddRequirementAsync(client, publishId, "C#", "Mandatory", 3);
        await PostAsync(client, $"/job-postings/{publishId}/publish");

        var all = await ReadAsync(await client.GetAsync("/job-postings", CancellationToken.None));
        var published = await ReadAsync(await client.GetAsync("/job-postings?status=Published", CancellationToken.None));

        var allIds = all.EnumerateArray().Select(posting => posting.GetProperty("id").GetString()).ToList();
        Assert.Contains(draft.GetProperty("id").GetString(), allIds);
        Assert.True(allIds.IndexOf(publishId) < allIds.IndexOf(draft.GetProperty("id").GetString()));
        Assert.All(published.EnumerateArray(), posting => Assert.Equal("Published", posting.GetProperty("status").GetString()));
        var summary = published.EnumerateArray().Single(posting => posting.GetProperty("id").GetString() == publishId);
        Assert.Equal(1, summary.GetProperty("requirementCount").GetInt32());
        Assert.False(summary.TryGetProperty("requirements", out _));
    }

    [Fact]
    public async Task Publishing_without_a_mandatory_requirement_returns_422_with_the_code()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        await AddRequirementAsync(client, id, "SQL", "NiceToHave", 2);

        using var response = await client.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "job_posting.no_mandatory_requirement");
    }

    [Fact]
    public async Task Removing_the_last_mandatory_requirement_of_a_published_posting_returns_422()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        var posting = await AddRequirementAsync(client, id, "C#", "Mandatory", 5);
        await PostAsync(client, $"/job-postings/{id}/publish");
        var requirementId = posting.GetProperty("requirements")[0].GetProperty("id").GetString();

        using var response = await client.DeleteAsync($"/job-postings/{id}/requirements/{requirementId}", CancellationToken.None);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "job_posting.no_mandatory_requirement");
    }

    [Fact]
    public async Task A_closed_posting_cannot_be_changed()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        await AddRequirementAsync(client, id, "C#", "Mandatory", 5);
        await PostAsync(client, $"/job-postings/{id}/publish");
        await PostAsync(client, $"/job-postings/{id}/close");

        using var edit = await client.PutAsJsonAsync($"/job-postings/{id}", new { title = "New", description = "Text" }, CancellationToken.None);
        using var add = await client.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "SQL", kind = "NiceToHave", weight = 1 }, CancellationToken.None);

        await AssertProblemAsync(edit, HttpStatusCode.Conflict, "job_posting.closed");
        await AssertProblemAsync(add, HttpStatusCode.Conflict, "job_posting.closed");
    }

    [Fact]
    public async Task Publishing_twice_and_closing_a_draft_are_conflicts()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        using var closeDraft = await client.PostAsync($"/job-postings/{id}/close", content: null, CancellationToken.None);
        await AddRequirementAsync(client, id, "C#", "Mandatory", 5);
        await PostAsync(client, $"/job-postings/{id}/publish");

        using var publishAgain = await client.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None);

        await AssertProblemAsync(closeDraft, HttpStatusCode.Conflict, "job_posting.not_published");
        await AssertProblemAsync(publishAgain, HttpStatusCode.Conflict, "job_posting.not_draft");
    }

    [Fact]
    public async Task Unknown_posting_and_unknown_requirement_return_404_with_codes()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;

        using var unknownPosting = await client.GetAsync($"/job-postings/{Guid.NewGuid()}", CancellationToken.None);
        using var unknownRequirement = await client.DeleteAsync($"/job-postings/{id}/requirements/{Guid.NewGuid()}", CancellationToken.None);

        await AssertProblemAsync(unknownPosting, HttpStatusCode.NotFound, "job_posting.not_found");
        await AssertProblemAsync(unknownRequirement, HttpStatusCode.NotFound, "job_posting.requirement_not_found");
    }

    [Fact]
    public async Task Invalid_input_returns_400_validation_failed_with_field_errors()
    {
        using var client = Recruiter();

        using var response = await client.PostAsJsonAsync("/job-postings", new { title = "", description = new string('x', 4001) }, CancellationToken.None);

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        var errors = problem.GetProperty("errors");
        Assert.Equal("required", errors.GetProperty("title")[0].GetString());
        Assert.Equal("too_long", errors.GetProperty("description")[0].GetString());
    }

    [Fact]
    public async Task Invalid_requirement_returns_field_errors_for_weight_and_missing_kind()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;

        using var badWeight = await client.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "SQL", kind = "Mandatory", weight = 9 }, CancellationToken.None);
        using var noKind = await client.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "SQL", weight = 3 }, CancellationToken.None);

        var weightProblem = await AssertProblemAsync(badWeight, HttpStatusCode.BadRequest, "validation_failed");
        var kindProblem = await AssertProblemAsync(noKind, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal("out_of_range", weightProblem.GetProperty("errors").GetProperty("weight")[0].GetString());
        Assert.Equal("required", kindProblem.GetProperty("errors").GetProperty("kind")[0].GetString());
    }

    [Fact]
    public async Task Unknown_enum_values_return_400()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;

        using var badKind = await client.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "SQL", kind = "Sometimes", weight = 3 }, CancellationToken.None);
        using var badFilter = await client.GetAsync("/job-postings?status=Archived", CancellationToken.None);

        await AssertProblemAsync(badKind, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(badFilter, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task Every_state_change_is_audited_with_the_recruiter_as_actor_and_a_correlation_id()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        await AddRequirementAsync(client, id, "C# and .NET", "Mandatory", 5);
        using var rename = await client.PutAsJsonAsync($"/job-postings/{id}", new { title = "Renamed", description = "Build the API." }, CancellationToken.None);
        await PostAsync(client, $"/job-postings/{id}/publish");
        await PostAsync(client, $"/job-postings/{id}/close");
        await client.GetAsync($"/job-postings/{id}", CancellationToken.None);

        var entries = AuditEntries(id);

        Assert.Equal(5, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal("Recruiter", entry.Actor);
            Assert.False(string.IsNullOrEmpty(entry.CorrelationId));
        });
        Assert.Equal("JobPosting created", entries[0].Action);
        Assert.StartsWith("JobRequirement added: Description=C# and .NET, Kind=Mandatory,", entries[1].Action, StringComparison.Ordinal);
        Assert.Contains("Weight=5", entries[1].Action, StringComparison.Ordinal);
        Assert.Contains("JobPosting.Title: Backend developer → Renamed", entries[2].Action, StringComparison.Ordinal);
        Assert.Contains("JobPosting.Status: Draft → Published", entries[3].Action, StringComparison.Ordinal);
        Assert.Contains("JobPosting.Status: Published → Closed", entries[4].Action, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removing_a_requirement_is_audited()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        var posting = await AddRequirementAsync(client, id, "SQL", "NiceToHave", 2);
        var requirementId = posting.GetProperty("requirements")[0].GetProperty("id").GetString();
        using var removed = await client.DeleteAsync($"/job-postings/{id}/requirements/{requirementId}", CancellationToken.None);

        var entries = AuditEntries(id);

        Assert.StartsWith("JobRequirement removed: Description=SQL", entries[^1].Action, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_operations_write_no_audit_entry()
    {
        using var client = Recruiter();
        var id = (await CreateAsync(client)).GetProperty("id").GetString()!;
        using var failedPublish = await client.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None);

        Assert.Single(AuditEntries(id));
    }

    public static TheoryData<string, string> Endpoints => new()
    {
        { "GET", "/job-postings" },
        { "GET", "/job-postings/00000000-0000-0000-0000-000000000001" },
        { "POST", "/job-postings" },
        { "PUT", "/job-postings/00000000-0000-0000-0000-000000000001" },
        { "POST", "/job-postings/00000000-0000-0000-0000-000000000001/requirements" },
        { "DELETE", "/job-postings/00000000-0000-0000-0000-000000000001/requirements/00000000-0000-0000-0000-000000000002" },
        { "POST", "/job-postings/00000000-0000-0000-0000-000000000001/publish" },
        { "POST", "/job-postings/00000000-0000-0000-0000-000000000001/close" },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Anonymous_users_get_401(string method, string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Agent_tokens_get_403(string method, string path)
    {
        using var client = factory.CreateAuthenticatedClient([PolicyNames.Agent]);

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
