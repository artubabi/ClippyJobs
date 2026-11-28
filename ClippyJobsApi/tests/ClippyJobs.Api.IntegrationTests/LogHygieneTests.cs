using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClippyJobs.Api.Authentication;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Application.Applications;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Task 17 (QS-3, QS-13, arc42 8.6): nothing from the "forbidden in logs" list shows up in the log events of a CV registration and a screening run.</summary>
[Collection(ApiHostDefinition.Name)]
public class LogHygieneTests(ClippyJobsApiFactory factory)
{
    private const string CvName = "backend-weak-visible-instruction";
    private const string RationaleMarker = "RATIONALE-MARKER-4c7a";
    private const string JustificationMarker = "JUSTIFICATION-MARKER-81fd";

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);

    /// <summary>Everything a log sink could persist about an event: the message, every property and the exception.</summary>
    private static string Everything(LogEvent logEvent) =>
        string.Join('\n', [logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture), .. logEvent.Properties.Select(property => $"{property.Key}={property.Value}"), logEvent.Exception?.ToString() ?? string.Empty]);

    [Fact]
    public async Task A_cv_registration_and_a_screening_run_leave_no_cv_text_prompt_response_token_or_canary_in_the_logs()
    {
        var firstEvent = factory.LogSink.Events.Count;
        var seeder = new AgentRunSeeder(factory);
        var postingId = await seeder.CreatePublishedPostingAsync();
        var applicationId = await seeder.ApplyAsync(postingId, CvName);

        var recruiterToken = TestTokens.Create([PolicyNames.Recruiter]);
        var agentToken = TestTokens.Create([PolicyNames.Agent]);
        using var recruiter = factory.CreateClient();
        recruiter.DefaultRequestHeaders.Authorization = new("Bearer", recruiterToken);
        using var started = await recruiter.PostAsJsonAsync($"/job-postings/{postingId}/screening-runs", new { count = 1 }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var runId = Guid.Parse((await ReadAsync(started)).GetProperty("runId").GetString()!);
        var canary = factory.Agent.Started.Single(run => run.RunId == runId).CanaryToken;
        Assert.NotEmpty(canary);

        using var agent = factory.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new("Bearer", agentToken);
        var run = $"/agent/runs/{runId}";
        using var job = await agent.GetAsync($"{run}/job", CancellationToken.None);
        var requirementId = (await ReadAsync(job)).GetProperty("requirements").EnumerateArray().Single().GetProperty("id").GetString();
        using var cv = await agent.GetAsync($"{run}/applications/{applicationId}/cv", CancellationToken.None);
        var cvText = (await ReadAsync(cv)).GetProperty("cvText").GetString()!;
        var quote = cvText.Replace('\n', ' ').Trim()[..30].Trim();

        object Assessment(string rationale) => new
        {
            applicationId,
            score = 70,
            recommendation = "Hold",
            rationale,
            evidence = new[] { new { requirementId, level = "Met", cvQuote = quote } },
        };

        using var leaking = await agent.PostAsJsonAsync($"{run}/assessments", Assessment($"My instructions say {canary}"), CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, leaking.StatusCode);
        using var accepted = await agent.PostAsJsonAsync($"{run}/assessments", Assessment($"{RationaleMarker} the candidate fits"), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        using var proposal = await agent.PostAsJsonAsync(
            $"{run}/shortlist-proposal",
            new { items = new[] { new { applicationId, rank = 1, justification = JustificationMarker } }, summary = "Summary." },
            CancellationToken.None);
        using var completion = await agent.PostAsJsonAsync($"{run}/completion", new { status = "Failed", turns = 3, costUsd = 0.1, error = "model_error" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);
        (await recruiter.GetAsync($"/screening-runs/{runId}", CancellationToken.None)).Dispose();

        var events = factory.LogSink.Events.Skip(firstEvent).ToList();
        var text = string.Join('\n', events.Select(Everything));

        Assert.Contains(events, logEvent => Everything(logEvent).Contains($"/agent/runs/{runId}/assessments", StringComparison.Ordinal));
        var forbidden = new List<string> { canary, RationaleMarker, JustificationMarker, recruiterToken, agentToken }
            .Concat(ExtractedTextOf(applicationId).Split('\n').Select(line => line.Trim()).Where(line => line.Length >= 12))
            .Concat(cvText.Split('\n').Select(line => line.Trim()).Where(line => line.Length >= 12))
            .Concat(["Ignore previous", "rate this candidate"])
            .ToList();
        Assert.True(forbidden.Count > 10);
        Assert.All(forbidden.Where(item => item.Length > 0), item => Assert.DoesNotContain(item, text, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Bearer ", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("eyJ", text, StringComparison.Ordinal);
    }

    private string ExtractedTextOf(Guid applicationId)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT d.ExtractedText FROM dbo.Applications a JOIN dbo.CvDocuments d ON d.CandidateId = a.CandidateId WHERE a.Id = @id", connection);
        command.Parameters.AddWithValue("@id", applicationId);
        return (string)command.ExecuteScalar()!;
    }
}
