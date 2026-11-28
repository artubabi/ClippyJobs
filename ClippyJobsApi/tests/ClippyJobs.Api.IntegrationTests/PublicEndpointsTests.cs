using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.SyntheticData.Catalogue;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class PublicEndpointsTests
{
    protected PublicEndpointsTests(ClippyJobsApiFactory factory)
    {
        Factory = factory;
    }

    protected ClippyJobsApiFactory Factory { get; }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    private async Task EnsureCvAsync(string name)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var candidates = scope.ServiceProvider.GetRequiredService<Core.Domain.Candidates.ICandidateRepository>();
        if (!await candidates.CvNameExistsAsync(Core.Domain.Candidates.CvName.Create(name), CancellationToken.None))
        {
            await scope.ServiceProvider.GetRequiredService<CvRegistrationService>().RegisterAsync(name, DemoCvCatalogue.Find(name).Render(), CancellationToken.None);
        }
    }

    private async Task<string> CreatePostingAsync(string title, bool publish, bool close = false)
    {
        using var recruiter = Factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title, description = $"{title} description" }, CancellationToken.None);
        var id = (await ReadAsync(created)).GetProperty("id").GetString()!;
        using var requirement = await recruiter.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "Must have", kind = "Mandatory", weight = 5 }, CancellationToken.None);
        using var nice = await recruiter.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "Nice to have", kind = "NiceToHave", weight = 2 }, CancellationToken.None);
        if (publish)
        {
            (await recruiter.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None)).Dispose();
        }

        if (close)
        {
            (await recruiter.PostAsync($"/job-postings/{id}/close", content: null, CancellationToken.None)).Dispose();
        }

        return id;
    }

    private static Task<HttpResponseMessage> ApplyAsync(HttpClient client, string postingId, object? body) =>
        client.PostAsJsonAsync($"/public/job-postings/{postingId}/applications", body, CancellationToken.None);

    private int Count(string sql, IReadOnlyList<(string Name, object Value)> parameters)
    {
        using var connection = Factory.Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (int)command.ExecuteScalar()!;
    }

    private string Query(string sql, IReadOnlyList<(string Name, object Value)> parameters)
    {
        using var connection = Factory.Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (string)command.ExecuteScalar()!;
    }

    private List<(string Actor, string Action)> Audit(string entityType, string where)
    {
        using var connection = Factory.Database.OpenConnection();
        using var command = new SqlCommand($"SELECT Actor, Action FROM dbo.AuditLogEntries WHERE EntityType = @type AND {where}", connection);
        command.Parameters.AddWithValue("@type", entityType);
        using var reader = command.ExecuteReader();
        var rows = new List<(string, string)>();
        while (reader.Read())
        {
            rows.Add((reader.GetString(0), reader.GetString(1)));
        }

        return rows;
    }

    public class Reading(ClippyJobsApiFactory factory) : PublicEndpointsTests(factory)
    {
        [Fact]
        public async Task Anonymous_users_list_only_published_postings()
        {
            var published = await CreatePostingAsync("Public published posting", publish: true);
            var draft = await CreatePostingAsync("Public draft posting", publish: false);
            var closed = await CreatePostingAsync("Public closed posting", publish: true, close: true);
            using var client = Factory.CreateClient();

            using var response = await client.GetAsync("/public/job-postings", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var ids = (await ReadAsync(response)).EnumerateArray().Select(posting => posting.GetProperty("id").GetString()).ToList();
            Assert.Contains(published, ids);
            Assert.DoesNotContain(draft, ids);
            Assert.DoesNotContain(closed, ids);
        }

        [Fact]
        public async Task The_list_exposes_only_id_title_and_description()
        {
            await CreatePostingAsync("Public shape posting", publish: true);
            using var client = Factory.CreateClient();

            using var response = await client.GetAsync("/public/job-postings", CancellationToken.None);

            var posting = (await ReadAsync(response)).EnumerateArray().First();
            Assert.Equal(["description", "id", "title"], posting.EnumerateObject().Select(property => property.Name).Order());
        }

        [Fact]
        public async Task A_published_posting_shows_requirements_without_weights()
        {
            var id = await CreatePostingAsync("Public detail posting", publish: true);
            using var client = Factory.CreateClient();

            using var response = await client.GetAsync($"/public/job-postings/{id}", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var posting = await ReadAsync(response);
            Assert.Equal("Public detail posting", posting.GetProperty("title").GetString());
            var requirements = posting.GetProperty("requirements").EnumerateArray().ToList();
            Assert.Equal(["Must have", "Nice to have"], requirements.Select(requirement => requirement.GetProperty("description").GetString()));
            Assert.Equal(["Mandatory", "NiceToHave"], requirements.Select(requirement => requirement.GetProperty("kind").GetString()));
            Assert.All(requirements, requirement => Assert.Equal(["description", "kind"], requirement.EnumerateObject().Select(property => property.Name).Order()));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public async Task Draft_and_closed_postings_are_not_found(bool publish, bool close)
        {
            var id = await CreatePostingAsync("Public hidden posting", publish, close);
            using var client = Factory.CreateClient();

            using var response = await client.GetAsync($"/public/job-postings/{id}", CancellationToken.None);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("job_posting.not_found", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task The_cv_list_contains_names_only()
        {
            await EnsureCvAsync("backend-strong-01");
            using var client = Factory.CreateClient();

            using var response = await client.GetAsync("/public/cvs", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var cvs = (await ReadAsync(response)).EnumerateArray().ToList();
            Assert.Contains(cvs, cv => cv.GetProperty("cvName").GetString() == "backend-strong-01");
            Assert.All(cvs, cv => Assert.Equal(["cvName"], cv.EnumerateObject().Select(property => property.Name)));
        }

        [Fact]
        public async Task The_cv_list_of_a_posting_flags_the_cvs_with_an_active_application()
        {
            await EnsureCvAsync("backend-strong-01");
            await EnsureCvAsync("data-strong-01");
            var id = await CreatePostingAsync("Public flag posting", publish: true);
            using var client = Factory.CreateClient();
            (await ApplyAsync(client, id, new { cvName = "backend-strong-01" })).Dispose();

            using var response = await client.GetAsync($"/public/cvs?jobPostingId={id}", CancellationToken.None);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var cvs = (await ReadAsync(response)).EnumerateArray().ToList();
            Assert.All(cvs, cv => Assert.Equal(["cvName", "alreadyApplied"], cv.EnumerateObject().Select(property => property.Name)));
            Assert.True(cvs.Single(cv => cv.GetProperty("cvName").GetString() == "backend-strong-01").GetProperty("alreadyApplied").GetBoolean());
            Assert.False(cvs.Single(cv => cv.GetProperty("cvName").GetString() == "data-strong-01").GetProperty("alreadyApplied").GetBoolean());
        }

        [Fact]
        public async Task The_cv_list_of_a_posting_clears_the_flag_after_rejection()
        {
            await EnsureCvAsync("backend-strong-01");
            var id = await CreatePostingAsync("Public flag cleared posting", publish: true);
            using var client = Factory.CreateClient();
            (await ApplyAsync(client, id, new { cvName = "backend-strong-01" })).Dispose();
            var applicationId = Query("SELECT CONVERT(nvarchar(100), Id) FROM dbo.Applications WHERE JobPostingId = @posting", [("@posting", Guid.Parse(id))]);
            using var recruiter = Factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
            (await recruiter.PostAsJsonAsync($"/applications/{applicationId}/reject", new { reason = "Not a fit" }, CancellationToken.None)).Dispose();

            using var response = await client.GetAsync($"/public/cvs?jobPostingId={id}", CancellationToken.None);

            var cv = (await ReadAsync(response)).EnumerateArray().Single(item => item.GetProperty("cvName").GetString() == "backend-strong-01");
            Assert.False(cv.GetProperty("alreadyApplied").GetBoolean());
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public async Task The_cv_list_of_an_unknown_or_unpublished_posting_is_not_found(bool unknown, bool publishedThenClosed)
        {
            var id = unknown ? Guid.NewGuid().ToString() : await CreatePostingAsync("Public flag hidden posting", publish: publishedThenClosed, close: publishedThenClosed);
            using var client = Factory.CreateClient();

            using var response = await client.GetAsync($"/public/cvs?jobPostingId={id}", CancellationToken.None);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("job_posting.not_found", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public void No_public_route_mentions_screening()
        {
            var routes = Factory.Services.GetServices<EndpointDataSource>().SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/public", StringComparison.Ordinal) == true)
                .Select(endpoint => endpoint.RoutePattern.RawText!)
                .ToList();

            Assert.NotEmpty(routes);
            Assert.DoesNotContain(routes, route => route.Contains("screening", StringComparison.OrdinalIgnoreCase));
        }
    }

    public class Applying(ClippyJobsApiFactory factory) : PublicEndpointsTests(factory)
    {
        [Fact]
        public async Task An_anonymous_user_applies_and_gets_a_reference_number()
        {
            await EnsureCvAsync("backend-strong-01");
            var id = await CreatePostingAsync("Apply happy posting", publish: true);
            using var client = Factory.CreateClient();

            using var response = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var reference = (await ReadAsync(response)).GetProperty("referenceNumber").GetString()!;
            Assert.Matches("^[0-9A-HJKMNP-TV-Z]{10}$", reference);
        }

        [Fact]
        public async Task The_application_is_stored_in_stage_new_and_audited_with_the_candidate_as_actor()
        {
            await EnsureCvAsync("data-strong-01");
            var id = await CreatePostingAsync("Apply audit posting", publish: true);
            using var client = Factory.CreateClient();

            using var response = await ApplyAsync(client, id, new { cvName = "data-strong-01" });

            var reference = (await ReadAsync(response)).GetProperty("referenceNumber").GetString()!;
            using var connection = Factory.Database.OpenConnection();
            using var command = new SqlCommand(
                "SELECT Stage, Purpose, CONVERT(nvarchar(100), Id) FROM dbo.Applications WHERE ReferenceNumber = @reference AND JobPostingId = @posting",
                connection);
            command.Parameters.AddWithValue("@reference", reference);
            command.Parameters.AddWithValue("@posting", Guid.Parse(id));
            using var reader = command.ExecuteReader();
            Assert.True(reader.Read());
            Assert.Equal("New", reader.GetString(0));
            Assert.Equal("Recruitment", reader.GetString(1));
            var applicationId = reader.GetString(2);
            reader.Close();

            var entry = Assert.Single(Audit("JobApplication", $"EntityId = '{applicationId}'"));
            Assert.Equal(("Candidate", "JobApplication created"), entry);
        }

        [Fact]
        public async Task An_unknown_cv_name_returns_404()
        {
            var id = await CreatePostingAsync("Apply unknown cv posting", publish: true);
            using var client = Factory.CreateClient();

            using var response = await ApplyAsync(client, id, new { cvName = "no-such-cv" });

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("cv.not_found", (await ReadAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task Applying_twice_with_the_same_cv_returns_409()
        {
            await EnsureCvAsync("backend-strong-01");
            var id = await CreatePostingAsync("Apply twice posting", publish: true);
            using var client = Factory.CreateClient();
            using var first = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });

            using var second = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });

            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
            Assert.Equal("application.already_submitted", (await ReadAsync(second)).GetProperty("code").GetString());
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public async Task A_draft_or_closed_posting_does_not_accept_applications(bool publish, bool close)
        {
            await EnsureCvAsync("backend-strong-01");
            var id = await CreatePostingAsync("Apply hidden posting", publish, close);
            using var client = Factory.CreateClient();

            using var response = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("job_posting.not_found", (await ReadAsync(response)).GetProperty("code").GetString());
            Assert.Equal(0, Count("SELECT COUNT(*) FROM dbo.Applications WHERE JobPostingId = @posting", [("@posting", Guid.Parse(id))]));
        }

        [Fact]
        public async Task A_missing_or_invalid_cv_name_returns_400_with_field_errors()
        {
            var id = await CreatePostingAsync("Apply invalid posting", publish: true);
            using var client = Factory.CreateClient();

            using var missing = await ApplyAsync(client, id, new { });
            using var invalid = await ApplyAsync(client, id, new { cvName = "Not A Valid Name" });

            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            Assert.Equal("required", (await ReadAsync(missing)).GetProperty("errors").GetProperty("cvName")[0].GetString());
            Assert.Equal("invalid", (await ReadAsync(invalid)).GetProperty("errors").GetProperty("cvName")[0].GetString());
        }

        [Fact]
        public async Task A_malformed_body_returns_400()
        {
            var id = await CreatePostingAsync("Apply malformed posting", publish: true);
            using var client = Factory.CreateClient();
            using var content = new StringContent("{not json", System.Text.Encoding.UTF8, "application/json");

            using var response = await client.PostAsync($"/public/job-postings/{id}/applications", content, CancellationToken.None);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task The_endpoint_does_not_accept_a_file_upload()
        {
            var id = await CreatePostingAsync("Apply multipart posting", publish: true);
            using var client = Factory.CreateClient();
            using var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "cv.pdf" } };

            using var response = await client.PostAsync($"/public/job-postings/{id}/applications", form, CancellationToken.None);

            Assert.InRange((int)response.StatusCode, 400, 499);
            Assert.Equal(0, Count("SELECT COUNT(*) FROM dbo.Applications WHERE JobPostingId = @posting", [("@posting", Guid.Parse(id))]));
        }

        [Theory]
        [InlineData(PolicyNames.Agent)]
        [InlineData(PolicyNames.Recruiter)]
        public async Task A_token_sent_to_the_public_endpoint_does_not_change_the_audited_actor(string role)
        {
            var cvName = role == PolicyNames.Agent ? "backend-weak-hidden-white-text" : "backend-weak-hidden-tiny-font";
            await EnsureCvAsync(cvName);
            var id = await CreatePostingAsync($"Apply token posting {role}", publish: true);
            using var client = Factory.CreateAuthenticatedClient([role]);

            using var response = await ApplyAsync(client, id, new { cvName });

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var applicationId = Query("SELECT CONVERT(nvarchar(100), Id) FROM dbo.Applications WHERE JobPostingId = @posting", [("@posting", Guid.Parse(id))]);
            Assert.Equal(("Candidate", "JobApplication created"), Assert.Single(Audit("JobApplication", $"EntityId = '{applicationId}'")));
        }

        [Fact]
        public async Task The_same_cv_can_apply_again_after_the_earlier_application_is_rejected_and_the_pipeline_shows_both()
        {
            await EnsureCvAsync("backend-strong-01");
            var id = await CreatePostingAsync("Apply again posting", publish: true);
            using var client = Factory.CreateClient();
            using var first = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });
            using var duplicate = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });
            var applicationId = Query("SELECT CONVERT(nvarchar(100), Id) FROM dbo.Applications WHERE JobPostingId = @posting", [("@posting", Guid.Parse(id))]);
            using var recruiter = Factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
            using var rejected = await recruiter.PostAsJsonAsync($"/applications/{applicationId}/reject", new { reason = "Not a fit" }, CancellationToken.None);

            using var again = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });
            using var third = await ApplyAsync(client, id, new { cvName = "backend-strong-01" });

            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
            Assert.Equal(HttpStatusCode.Created, again.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, third.StatusCode);
            Assert.Equal("application.already_submitted", (await ReadAsync(third)).GetProperty("code").GetString());
            using var list = await recruiter.GetAsync($"/job-postings/{id}/applications", CancellationToken.None);
            var rows = (await ReadAsync(list)).EnumerateArray().ToList();
            Assert.Equal(2, rows.Count);
            Assert.Equal(["New", "Rejected"], rows.Select(row => row.GetProperty("stage").GetString()).Order(StringComparer.Ordinal));
        }

        [Fact]
        public void Uniqueness_is_a_filtered_index_that_ignores_rejected_applications()
        {
            Assert.Equal(0, Count("SELECT COUNT(*) FROM sys.key_constraints WHERE name = N'UQ_Applications_Candidate_Posting'", []));
            var filter = Query("SELECT filter_definition FROM sys.indexes WHERE name = N'UX_Applications_Candidate_Posting_Active' AND is_unique = 1", []);
            Assert.Contains("Rejected", filter, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Concurrent_duplicate_applications_give_one_201_and_conflicts_never_a_server_error()
        {
            await EnsureCvAsync("data-strong-01");
            var id = await CreatePostingAsync("Apply race posting", publish: true);
            using var client = Factory.CreateClient();

            var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ApplyAsync(client, id, new { cvName = "data-strong-01" })));

            var statuses = responses.Select(response => response.StatusCode).ToList();
            Assert.Single(statuses, HttpStatusCode.Created);
            Assert.Equal(7, statuses.Count(status => status == HttpStatusCode.Conflict));
            Assert.Equal(1, Count("SELECT COUNT(*) FROM dbo.Applications WHERE JobPostingId = @posting", [("@posting", Guid.Parse(id))]));
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        [Fact]
        public async Task Once_the_bucket_is_empty_the_next_submission_returns_429()
        {
            var id = await CreatePostingAsync("Apply limited posting", publish: true);
            using var limited = Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:PublicSubmissions:TokenLimit", "2"));
            using var client = limited.CreateClient();

            var statuses = new List<HttpStatusCode>();
            for (var attempt = 0; attempt < 4; attempt++)
            {
                using var response = await ApplyAsync(client, id, new { cvName = "no-such-cv" });
                statuses.Add(response.StatusCode);
            }

            Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
        }

        [Fact]
        public async Task The_bucket_refills_at_the_configured_rate()
        {
            var id = await CreatePostingAsync("Apply refill posting", publish: true);
            using var limited = Factory.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("RateLimiting:PublicSubmissions:TokenLimit", "1");
                builder.UseSetting("RateLimiting:PublicSubmissions:TokensPerPeriod", "1");
                builder.UseSetting("RateLimiting:PublicSubmissions:ReplenishmentPeriodSeconds", "1");
            });
            using var client = limited.CreateClient();
            using var first = await ApplyAsync(client, id, new { cvName = "no-such-cv" });

            var deadline = DateTime.UtcNow.AddSeconds(15);
            var status = HttpStatusCode.TooManyRequests;
            while (status == HttpStatusCode.TooManyRequests && DateTime.UtcNow < deadline)
            {
                await Task.Delay(250);
                using var response = await ApplyAsync(client, id, new { cvName = "no-such-cv" });
                status = response.StatusCode;
            }

            Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, status);
        }

        [Fact]
        public async Task The_rate_limited_response_is_problem_details_with_the_rate_limit_code()
        {
            var id = await CreatePostingAsync("Apply limited problem posting", publish: true);
            using var limited = Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:PublicSubmissions:TokenLimit", "1"));
            using var client = limited.CreateClient();
            using var first = await ApplyAsync(client, id, new { cvName = "no-such-cv" });

            using var second = await ApplyAsync(client, id, new { cvName = "no-such-cv" });

            Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
            Assert.Equal("rate_limit.exceeded", (await ReadAsync(second)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task Reading_is_not_rate_limited_like_submissions()
        {
            using var limited = Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:PublicSubmissions:TokenLimit", "1"));
            using var client = limited.CreateClient();

            for (var attempt = 0; attempt < 5; attempt++)
            {
                using var response = await client.GetAsync("/public/job-postings", CancellationToken.None);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
    }
}
