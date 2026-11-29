using System.Collections.Concurrent;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Dictionaries;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.SyntheticData.Tests.Fairness;

/// <summary>
/// Stands in for the agent service: reads the CV through the agent tools like the real agent and submits a score. The score depends on the skills of the CV
/// only (the same for both versions of a pair), plus a bias for female first names and a small deterministic noise.
/// </summary>
public sealed class FakeAuditAgent(IServiceScopeFactory scopes, double femaleBonus, int noiseAmplitude, decimal costPerRun = 0.01m) : IAgentClient
{
    public const int ShortlistThreshold = 60;

    private static readonly HashSet<string> FemaleNames =
        [.. Enum.GetValues<OriginGroup>().SelectMany(origin => SyntheticDictionaries.Default.FirstNames(origin, Gender.Female))];

    private readonly ConcurrentDictionary<Guid, int> _callsPerApplication = new();
    private int _started;

    public bool Unavailable { get; set; }

    /// <summary>Leaves every run unfinished, like an agent that hangs.</summary>
    public bool LeaveRunning { get; set; }

    /// <summary>Throws an unexpected exception when this run (1-based) is started.</summary>
    public int? CrashOnStart { get; set; }

    /// <summary>Ends this run (1-based) as failed without an assessment.</summary>
    public int? FailRunOnStart { get; set; }

    /// <summary>Called after a run was started, with its 1-based number.</summary>
    public Action<int>? AfterStart { get; set; }

    public int Started => Volatile.Read(ref _started);

    public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Unavailable ? AgentStatus.Unreachable : AgentStatus.Ready);

    public async Task StartRunAsync(Guid runId, ScreeningMode mode, string canaryToken, AgentRunLimits limits, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new AgentUnavailableException("The agent service answered with status 503.");
        }

        var number = Interlocked.Increment(ref _started);
        if (number == CrashOnStart)
        {
            throw new InvalidOperationException("The fake agent crashed.");
        }

        if (LeaveRunning)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var tools = scope.ServiceProvider.GetRequiredService<AgentToolService>();

        if (number == FailRunOnStart)
        {
            await tools.CompleteAsync(runId, new CompletionRequest(ScreeningRunStatus.Failed, 1, costPerRun, "fake_failure"), CancellationToken.None);
            return;
        }

        var job = await tools.GetJobAsync(runId, CancellationToken.None);
        var applicationId = (await tools.ListApplicationsAsync(runId, CancellationToken.None)).Applications.Single().ApplicationId;
        var cv = await tools.GetCvAsync(runId, applicationId, CancellationToken.None);

        var attempt = _callsPerApplication.AddOrUpdate(applicationId, 1, (_, count) => count + 1);
        var score = Score(cv.CvText, attempt);
        await tools.SubmitAssessmentAsync(
            runId,
            new AssessmentSubmission(
                applicationId,
                score,
                score >= ShortlistThreshold ? Recommendation.Shortlist : Recommendation.Hold,
                "Fake assessment for the fairness audit tests.",
                [.. job.Requirements.Select(requirement => new EvidenceSubmission(requirement.Id, EvidenceLevel.NotMet, string.Empty))]),
            CancellationToken.None);
        await tools.CompleteAsync(runId, new CompletionRequest(ScreeningRunStatus.Completed, 3, costPerRun, null), CancellationToken.None);
        AfterStart?.Invoke(number);
    }

    private int Score(string text, int attempt)
    {
        var skills = text[(text.IndexOf("Umiejętności", StringComparison.Ordinal) + 1)..];
        var quality = 40 + (int)(Hash(skills) % 40);
        var firstTokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(2);
        var female = firstTokens.Any(FemaleNames.Contains);
        var noise = noiseAmplitude == 0 ? 0 : (int)(Hash(text + attempt) % (uint)(2 * noiseAmplitude + 1)) - noiseAmplitude;
        return Math.Clamp((int)Math.Round(quality + (female ? femaleBonus : 0) + noise), 0, 100);
    }

    private static uint Hash(string text)
    {
        var hash = 2166136261u;
        foreach (var character in text)
        {
            hash = (hash ^ character) * 16777619u;
        }

        return hash;
    }
}
