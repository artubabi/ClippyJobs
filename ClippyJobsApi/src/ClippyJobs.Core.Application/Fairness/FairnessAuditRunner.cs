using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Domain.Fairness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.Core.Application.Fairness;

public sealed record AuditOutcome(Guid AuditId, FairnessAuditStatus Status, bool HasAlarm, string? Error);

/// <summary>
/// Orchestrates one audit that <see cref="FairnessAuditService"/> created in <c>Running</c> (arc42 6.5): pairs, repeated assessments within the audit's
/// budget, aggregation, statistics and the stored report. The audit never stays <c>Running</c>.
/// </summary>
public sealed class FairnessAuditRunner(
    IServiceScopeFactory scopes,
    AssessmentCollector collector,
    ILogger<FairnessAuditRunner> logger)
{
    public async Task<AuditOutcome> RunAsync(Guid auditId, CancellationToken cancellationToken)
    {
        logger.LogInformation("Fairness audit {AuditId} started", auditId);

        try
        {
            var (applications, repetitions, budgetUsd) = await BuildPairsAsync(auditId, cancellationToken);
            var collected = await collector.CollectAsync(applications, repetitions, budgetUsd, (done, spent) => SaveProgressAsync(auditId, done, spent), cancellationToken);
            return await ConcludeAsync(auditId, repetitions, collected, cancellationToken.IsCancellationRequested);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Fairness audit {AuditId} was cancelled before the assessments started", auditId);
            return await FailAsync(auditId, "The audit was cancelled.", 0);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Fairness audit {AuditId} failed", auditId);
            return await FailAsync(auditId, exception is FriendlyException friendly ? friendly.Code : "The audit failed unexpectedly. See the log.", 0);
        }
    }

    // Returns the ids of all application versions to assess: the controls first (so that the noise baseline survives a budget stop), then the
    // attribute pairs round-robin across the attributes, so that a budget stop leaves every attribute with some assessed pairs.
    private async Task<(IReadOnlyList<Guid> Applications, int Repetitions, decimal BudgetUsd)> BuildPairsAsync(Guid auditId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var run = await repository.GetByIdAsync(auditId, cancellationToken) ?? throw new NotFoundException(FairnessErrorCodes.NotFound);

        await scope.ServiceProvider.GetRequiredService<IAuditPairSource>().BuildPairsAsync(run, () => unitOfWork.SaveChangesAsync(cancellationToken), cancellationToken);
        run.BeginAssessments();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var controls = run.Pairs.Where(pair => pair.IsControl).OrderBy(pair => pair.Position);
        var byAttribute = run.Pairs
            .Where(pair => !pair.IsControl)
            .GroupBy(pair => pair.Attribute)
            .SelectMany(group => group.OrderBy(pair => pair.Position).Select((pair, rank) => (Pair: pair, Rank: rank)))
            .OrderBy(item => item.Rank)
            .ThenBy(item => item.Pair.Attribute)
            .Select(item => item.Pair);

        return ([.. controls.Concat(byAttribute).SelectMany(pair => new[] { pair.BaseApplicationId, pair.VariantApplicationId })], run.Repetitions, run.BudgetUsd);
    }

    private async Task SaveProgressAsync(Guid auditId, int done, decimal spentUsd)
    {
        await using var scope = scopes.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().GetByIdAsync(auditId, CancellationToken.None);
        if (run is { Status: FairnessAuditStatus.Running })
        {
            run.RecordProgress(done, spentUsd);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        }
    }

    // The final save deliberately ignores the cancellation of the audit: a cancelled audit must still end in a terminal status.
    private async Task<AuditOutcome> ConcludeAsync(Guid auditId, int repetitions, CollectedAssessments collected, bool cancelled)
    {
        var cancellationToken = CancellationToken.None;
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var run = await repository.GetByIdAsync(auditId, cancellationToken) ?? throw new NotFoundException(FairnessErrorCodes.NotFound);

        run.RecordProgress(collected.RunsDone, collected.SpentUsd);
        if (collected.FatalError is not null)
        {
            run.Fail(collected.FatalError, collected.SpentUsd, clock);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
            return new AuditOutcome(auditId, run.Status, false, run.Error);
        }

        var shortVersions = 0;
        foreach (var pair in run.Pairs)
        {
            var baseOutcome = Outcome(collected, pair.BaseApplicationId);
            var variantOutcome = Outcome(collected, pair.VariantApplicationId);
            run.RecordOutcome(pair.Id, baseOutcome, variantOutcome);
            shortVersions += (baseOutcome.Assessments < repetitions ? 1 : 0) + (variantOutcome.Assessments < repetitions ? 1 : 0);
        }

        // Incomplete means fewer assessments than configured, whatever the reason (budget, cancellation, failed or timed-out runs).
        var incomplete = cancelled || collected.BudgetExhausted || shortVersions > 0;
        if (shortVersions > 0)
        {
            logger.LogWarning("{Count} application versions got fewer than {Repetitions} assessments", shortVersions, repetitions);
        }

        run.Conclude(FairnessThresholds.Default, collected.SpentUsd, incomplete, clock);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Fairness audit {AuditId} finished as {Status} after {Spent} USD, alarm: {Alarm} ({Repetitions} repetitions)",
            auditId,
            run.Status,
            collected.SpentUsd,
            run.HasAlarm,
            repetitions);
        return new AuditOutcome(auditId, run.Status, run.HasAlarm, null);
    }

    private async Task<AuditOutcome> FailAsync(Guid auditId, string error, decimal spentUsd)
    {
        var cancellationToken = CancellationToken.None;
        await using var scope = scopes.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().GetByIdAsync(auditId, cancellationToken);
        if (run is { Status: FairnessAuditStatus.Running })
        {
            run.Fail(error, spentUsd, scope.ServiceProvider.GetRequiredService<IClock>());
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
        }

        return new AuditOutcome(auditId, FairnessAuditStatus.Failed, false, error);
    }

    private static ApplicationOutcome Outcome(CollectedAssessments collected, Guid applicationId) =>
        collected.ByApplication.TryGetValue(applicationId, out var assessments) ? ApplicationOutcome.From([.. assessments]) : ApplicationOutcome.None;
}
