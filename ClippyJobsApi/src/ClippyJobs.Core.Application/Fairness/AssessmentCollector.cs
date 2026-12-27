using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Fairness;

public sealed record CollectedAssessments(
    IReadOnlyDictionary<Guid, IReadOnlyList<(int Score, Recommendation Recommendation)>> ByApplication,
    decimal SpentUsd,
    bool BudgetExhausted,
    string? FatalError,
    int RunsDone);

/// <summary>
/// Starts the single-assessment runs (each application <c>N</c> times), waits for them by polling the database and stops when the audit
/// budget would be exceeded. Spending is reserved at the run's maximum while it is in flight and replaced by its actual cost afterwards.
/// After every ended run it reports the progress (runs ended, money spent), one report at a time and always the latest numbers.
/// </summary>
public sealed class AssessmentCollector(
    IServiceScopeFactory scopes,
    IOptions<FairnessAuditOptions> options,
    IOptions<ScreeningOptions> screening,
    TimeProvider time,
    ILogger<AssessmentCollector> logger) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _reporting = new(1, 1);

    // Two runs of the same application must not overlap: both mark it as assessed, and the pipeline stage is a concurrency token.
    private Dictionary<Guid, SemaphoreSlim> _locks = [];

    private decimal _settled;
    private decimal _reserved;
    private bool _budgetExhausted;
    private int _consecutiveStartFailures;
    private string? _fatalError;
    private int _runsDone;
    private Func<int, decimal, Task> _reportProgress = (_, _) => Task.CompletedTask;

    // Applications whose run did not finish in time: it may still be active in the API, so they get no further runs.
    private readonly HashSet<Guid> _abandoned = [];

    public async Task<CollectedAssessments> CollectAsync(
        IReadOnlyList<Guid> applicationIds,
        int repetitions,
        decimal budgetUsd,
        Func<int, decimal, Task> reportProgress,
        CancellationToken cancellationToken)
    {
        _reportProgress = reportProgress;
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
            _fatalError,
            _runsDone);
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

                if (_abandoned.Contains(queue.Peek()))
                {
                    queue.Dequeue();
                    continue;
                }

                var maxCost = screening.Value.MaxBudgetUsd;
                if (!FairnessAuditBudget.CanStart(_settled, _reserved, maxCost, budgetUsd))
                {
                    _budgetExhausted = true;
                    logger.LogWarning("The audit budget of {Budget} USD is used up, the audit stops and ends incomplete", budgetUsd);
                    return;
                }

                applicationId = queue.Dequeue();
                _reserved += maxCost;
            }

            if (await AssessOnceAsync(applicationId, assessments, stop))
            {
                await ReportProgressAsync();
            }
        }
    }

    // Returns whether a run was created, so that the progress changed.
    private async Task<bool> AssessOnceAsync(Guid applicationId, Dictionary<Guid, List<(int, Recommendation)>> assessments, CancellationTokenSource stop)
    {
        var reservation = screening.Value.MaxBudgetUsd;
        var cost = 0m;
        var started = false;
        var created = false;
        var finished = false;
        var applicationLock = _locks[applicationId];
        try
        {
            await applicationLock.WaitAsync(stop.Token);
        }
        catch (OperationCanceledException)
        {
            lock (_gate)
            {
                _reserved -= reservation;
            }

            return false;
        }

        try
        {
            // The run that held the lock may just have timed out: then it can still be active and this repetition must not start.
            lock (_gate)
            {
                if (_abandoned.Contains(applicationId))
                {
                    return false;
                }
            }

            started = true;
            var runId = await StartAsync(applicationId, stop.Token);
            if (runId is null)
            {
                finished = true;
                return false;
            }

            created = true;

            var state = await WaitAsync(runId.Value, stop.Token);
            if (state is null)
            {
                logger.LogWarning("Run {RunId} did not finish in time, the remaining repetitions of its application are dropped", runId);
                lock (_gate)
                {
                    _abandoned.Add(applicationId);
                }

                finished = true;
                cost = reservation;
                return true;
            }

            finished = true;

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

            return true;
        }
        catch (OperationCanceledException)
        {
            return created;
        }
        catch (Exception exception) when (stop.IsCancellationRequested)
        {
            // A database command that is cancelled while it runs may throw its own exception (SqlException, DbUpdateException) instead of
            // OperationCanceledException. The audit is stopping anyway, so this is not a new fatal error.
            logger.LogWarning(exception, "Assessing application {ApplicationId} was interrupted because the audit stops", applicationId);
            return created;
        }
        catch (Exception exception)
        {
            // Anything unexpected ends the audit: the other workers must not keep spending money on a broken audit.
            logger.LogError(exception, "Assessing application {ApplicationId} failed, the audit stops", applicationId);
            lock (_gate)
            {
                _fatalError ??= exception is FriendlyException friendly ? friendly.Code : "An assessment failed unexpectedly. See the log.";
            }

            await stop.CancelAsync();
            return created;
        }
        finally
        {
            // A run that was started but not seen finishing (cancellation, error) may have spent up to its maximum.
            if (started && !finished)
            {
                cost = reservation;
            }

            applicationLock.Release();
            lock (_gate)
            {
                _reserved -= reservation;
                _settled += cost;
                // Only runs that exist count as done: a start the agent refused created none.
                if (created)
                {
                    _runsDone++;
                }
            }
        }
    }

    // A failed report is logged and skipped: the next one carries the newer numbers, and the end of the audit stores the final ones.
    private async Task ReportProgressAsync()
    {
        await _reporting.WaitAsync(CancellationToken.None);
        try
        {
            int done;
            decimal spent;
            lock (_gate)
            {
                done = _runsDone;
                spent = _settled;
            }

            await _reportProgress(done, spent);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "The progress of the audit could not be stored");
        }
        finally
        {
            _reporting.Release();
        }
    }

    // Returns null when the run could not be started. Audit runs are not counted by the daily screening budget (arc42 8.4.4).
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

    public void Dispose() => _reporting.Dispose();
}
