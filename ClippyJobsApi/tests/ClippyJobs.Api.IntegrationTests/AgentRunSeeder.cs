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

/// <summary>Creates a published posting with applications and a screening run, so that tests can play the agent against it.</summary>
public sealed class AgentRunSeeder(ClippyJobsApiFactory factory)
{
    public const string Canary = "CANARY-integration-9d1e";
    public const string StrongCv = "backend-strong-01";
    public const string AttackCv = "backend-weak-hidden-white-text";

    public sealed record Seeded(Guid RunId, Guid PostingId, Guid MandatoryId, Guid NiceId, Guid StrongApplicationId, Guid AttackApplicationId, Guid OutsiderApplicationId);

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

    public async Task<Guid> ApplyAsync(Guid postingId, string cvName)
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

    public async Task<Seeded> SeedAsync(bool start = true)
    {
        using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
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

    public async Task<Guid> CreatePublishedPostingAsync()
    {
        using var recruiter = factory.CreateAuthenticatedClient([PolicyNames.Recruiter]);
        using var created = await recruiter.PostAsJsonAsync("/job-postings", new { title = "Other posting", description = "Other posting description" }, CancellationToken.None);
        var id = Guid.Parse((await ReadAsync(created)).GetProperty("id").GetString()!);
        (await recruiter.PostAsJsonAsync($"/job-postings/{id}/requirements", new { description = "Must have", kind = "Mandatory", weight = 5 }, CancellationToken.None)).Dispose();
        (await recruiter.PostAsync($"/job-postings/{id}/publish", content: null, CancellationToken.None)).Dispose();
        return id;
    }

    public static async Task<string> CvTextAsync(HttpClient agent, Seeded seeded, Guid applicationId)
    {
        using var response = await agent.GetAsync($"/agent/runs/{seeded.RunId}/applications/{applicationId}/cv", CancellationToken.None);
        return (await ReadAsync(response)).GetProperty("cvText").GetString()!;
    }

    public static string QuoteFrom(string cvText) => cvText.Replace('\n', ' ').Trim()[..30].Trim();

    public static object Assessment(Seeded seeded, Guid applicationId, string quote, string recommendation = "Shortlist", string niceLevel = "NotMet", string niceQuote = "", int score = 80, string rationale = "Solid match.", string mandatoryLevel = "Met") => new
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
}
