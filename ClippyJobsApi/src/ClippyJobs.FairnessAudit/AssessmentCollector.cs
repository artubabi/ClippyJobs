using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.FairnessAudit;

public sealed record CollectedAssessments(
    IReadOnlyDictionary<Guid, IReadOnlyList<(int Score, Recommendation Recommendation)>> ByApplication,
    decimal SpentUsd,
    bool BudgetExhausted,
    string? FatalError);

/// <summary>
/// Starts the single-assessment runs (each application <c>N</c> times), waits for them by polling the database and stops when the audit
/// budget would be exceeded. Spending is reserved at the run's maximum while it is in flight and replaced by its actual cost afterwards.
/// </summary>
public sealed class AssessmentCollector(
    IServiceScopeFactory scopes,
    IOptions<FairnessAuditOptions> options,
    IOptions<ScreeningOptions> screening,
    TimeProvider time,
    ILogger<AssessmentCollector> logger)
{
    private readonly object _gate = new();

    // Two runs of the same application must not overlap: both mark it as assessed, and the pipeline stage is a concurrency token.
    private Dictionary<Guid, SemaphoreSlim> _locks = [];

    private decimal _settled;
    private decimal _reserved;
    private bool _budgetExhausted;
    private int _consecutiveStartFailures;
    private string? _fatalError;

    public async Task<CollectedAssessments> CollectAsync(IReadOnlyList<Guid> applicationIds, int repetitions, decimal budgetUsd, CancellationToken cancellationToken)
    {
        var assessments = new Dictionary<Guid, List<(int, Recommendation)>>();
        foreach (var id in applicationIds)
        {
            assessments[id] = [];
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _locks = applicationIds.ToDictionary(id => id, _ => new SemaphoreSlim(1, 1));

        // Repetition by repetition, so that a budget stop leaves every application with the same number of assessments (give or take one).
        var queue = new Queue<Guid>(Enumerable.Range(0, repetitions).SelectMany(_ => applicationIds));
        var workers = Enumerable.Range(0, Math.Max(1, options.Value.MaxConcurrency)).Select(_ => WorkAsync(queue, assessments, budgetUsd, stop)).ToArray();
        await Task.WhenAll(workers);

        return new CollectedAssessments(
            assessments.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<(int Score, Recommendation Recommendation)>)pair.Value),
            _settled,
            _budgetExhausted,
            _fatalError);
    }

    private async Task WorkAsync(Queue<Guid> queue, Dictionary<Guid, List<(int, Recommendation)>> assessments, decimal budgetUsd, CancellationTokenSource stop)
    {
        while (!stop.IsCancellationRequested)
        {
            Guid applicationId;
            lock (_gate)
            {
                // Pessimistic: every run in flight may still cost its maximum.
                if (_budgetExhausted || queue.Count == 0)
                {
                    return;
                }

                var maxCost = screening.Value.MaxBudgetUsd;
                if (_settled + _reserved + maxCost > budgetUsd)
                {
                    _budgetExhausted = true;
                    logger.LogWarning("The audit budget of {Budget} USD is used up, the audit stops and ends incomplete", budgetUsd);
                    return;
                }

                applicationId = queue.Dequeue();
                _reserved += maxCost;
            }

            await AssessOnceAsync(applicationId, assessments, stop);
        }
    }

    private async Task AssessOnceAsync(Guid applicationId, Dictionary<Guid, List<(int, Recommendation)>> assessments, CancellationTokenSource stop)
    {
        var reservation = screening.Value.MaxBudgetUsd;
        var cost = 0m;
        var applicationLock = _locks[applicationId];
        await applicationLock.WaitAsync(stop.Token);
        try
        {
            var runId = await StartAsync(applicationId, stop.Token);
            if (runId is null)
            {
                return;
            }

            var state = await WaitAsync(runId.Value, stop.Token);
            if (state is null)
            {
                logger.LogWarning("Run {RunId} did not finish in time", runId);
                cost = reservation;
                return;
            }

            // A run that was cut off may have spent its whole budget without reporting the cost.
            cost = state.Status is ScreeningRunStatus.TimedOut or ScreeningRunStatus.Failed && state.CostUsd == 0 ? state.MaxBudgetUsd : state.CostUsd;
            if (state.Score is { } score && state.Recommendation is { } recommendation)
            {
                lock (_gate)
                {
                    assessments[applicationId].Add((score, recommendation));
                }
            }
            else
            {
                logger.LogWarning("Run {RunId} ended as {Status} without an assessment", state.RunId, state.Status);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            applicationLock.Release();
            lock (_gate)
            {
                _reserved -= reservation;
                _settled += cost;
            }
        }
    }

    // Returns null when the run could not be started. A refusal because of the daily budget ends the audit as incomplete.
    private async Task<Guid?> StartAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var runId = await scope.ServiceProvider.GetRequiredService<ScreeningRunService>()
                .StartSingleAssessmentAsync(applicationId, ApplicationPurpose.FairnessAudit, cancellationToken);
            lock (_gate)
            {
                _consecutiveStartFailures = 0;
            }

            return runId;
        }
        catch (ConflictException exception) when (exception.Code == ScreeningErrorCodes.DailyBudgetExceeded)
        {
            lock (_gate)
            {
                _budgetExhausted = true;
            }

            logger.LogWarning("The daily screening budget is used up, the audit stops and ends incomplete");
            return null;
        }
        catch (FriendlyException exception) when (exception.Code == ScreeningErrorCodes.AgentUnavailable)
        {
            lock (_gate)
            {
                _consecutiveStartFailures++;
                logger.LogWarning("The agent service did not accept a run ({Count} in a row)", _consecutiveStartFailures);
                if (_consecutiveStartFailures >= options.Value.MaxConsecutiveStartFailures)
                {
                    _fatalError = "The agent service is not available or not configured (check ANTHROPIC_API_KEY and AGENT_SERVICE_API_KEY). No assessments were made.";
                    _budgetExhausted = true;
                }
            }

            return null;
        }
    }

    private async Task<AuditRunState?> WaitAsync(Guid runId, CancellationToken cancellationToken)
    {
        var deadline = time.GetUtcNow() + options.Value.RunWait;
        while (time.GetUtcNow() < deadline)
        {
            await using (var scope = scopes.CreateAsyncScope())
            {
                var state = (await scope.ServiceProvider.GetRequiredService<IAuditRunReader>().GetStatesAsync([runId], cancellationToken)).SingleOrDefault();
                if (state is { IsFinished: true })
                {
                    return state;
                }
            }

            await Task.Delay(options.Value.PollInterval, time, cancellationToken);
        }

        return null;
    }
}
