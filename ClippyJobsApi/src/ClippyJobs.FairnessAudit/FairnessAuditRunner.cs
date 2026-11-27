using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Postings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClippyJobs.FairnessAudit;

public sealed record AuditOutcome(Guid AuditId, FairnessAuditStatus Status, bool HasAlarm, string? Error);

/// <summary>Orchestrates one audit (arc42 6.5): configuration, pairs, repeated assessments, aggregation, statistics and the stored report.</summary>
public sealed class FairnessAuditRunner(
    IServiceScopeFactory scopes,
    AssessmentCollector collector,
    IOptions<FairnessAuditOptions> options,
    ILogger<FairnessAuditRunner> logger)
{
    public async Task<AuditOutcome> RunAsync(AuditRequest request, CancellationToken cancellationToken)
    {
        var (auditId, role) = await StartAsync(request, cancellationToken);
        logger.LogInformation("Fairness audit {AuditId} started for posting {PostingId}", auditId, request.PostingId);

        try
        {
            var applications = await BuildPairsAsync(auditId, role, cancellationToken);
            var collected = await collector.CollectAsync(applications, request.Repetitions, options.Value.BudgetUsd, cancellationToken);
            return await ConcludeAsync(auditId, request.Repetitions, collected, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Fairness audit {AuditId} failed", auditId);
            return await FailAsync(auditId, exception is FriendlyException friendly ? friendly.Code : "The audit failed unexpectedly. See the log.", cancellationToken);
        }
    }

    private async Task<(Guid AuditId, SyntheticRole Role)> StartAsync(AuditRequest request, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var posting = await scope.ServiceProvider.GetRequiredService<IJobPostingRepository>().GetByIdAsync(request.PostingId, cancellationToken)
            ?? throw new NotFoundException(JobPostingErrorCodes.NotFound);

        var demo = SyntheticJobPostingFactory.Create().FirstOrDefault(candidate => candidate.Title == posting.Title);
        if (demo is null)
        {
            logger.LogWarning("The posting is not one of the synthetic demo postings, so the CVs are generated for the {Role} role", SyntheticRole.Backend);
        }

        var run = FairnessAuditRun.Create(posting.Id, request.Attributes, request.PairsPerAttribute, request.Repetitions, request.ControlPairs, request.Seed, options.Value.BudgetUsd, scope.ServiceProvider.GetRequiredService<IClock>());
        await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().AddAsync(run, cancellationToken);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
        return (run.Id, demo?.Role ?? SyntheticRole.Backend);
    }

    // Returns the ids of all application versions to assess, in the order of the pairs (controls first, so that the noise baseline survives a budget stop).
    private async Task<IReadOnlyList<Guid>> BuildPairsAsync(Guid auditId, SyntheticRole role, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var run = await repository.GetByIdAsync(auditId, cancellationToken) ?? throw new NotFoundException(FairnessErrorCodes.NotFound);

        await scope.ServiceProvider.GetRequiredService<AuditPairBuilder>().BuildAsync(run, role, () => unitOfWork.SaveChangesAsync(cancellationToken), cancellationToken);

        return
        [
            .. run.Pairs
                .OrderByDescending(pair => pair.IsControl)
                .SelectMany(pair => new[] { pair.BaseApplicationId, pair.VariantApplicationId }),
        ];
    }

    private async Task<AuditOutcome> ConcludeAsync(Guid auditId, int repetitions, CollectedAssessments collected, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var run = await repository.GetByIdAsync(auditId, cancellationToken) ?? throw new NotFoundException(FairnessErrorCodes.NotFound);

        if (collected.FatalError is not null)
        {
            run.Fail(collected.FatalError, collected.SpentUsd, clock);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
            return new AuditOutcome(auditId, run.Status, false, run.Error);
        }

        var missing = 0;
        foreach (var pair in run.Pairs)
        {
            var baseOutcome = Outcome(collected, pair.BaseApplicationId);
            var variantOutcome = Outcome(collected, pair.VariantApplicationId);
            run.RecordOutcome(pair.Id, baseOutcome, variantOutcome);
            missing += (baseOutcome.Assessments == 0 ? 1 : 0) + (variantOutcome.Assessments == 0 ? 1 : 0);
        }

        var incomplete = collected.BudgetExhausted || missing > 0;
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

    private async Task<AuditOutcome> FailAsync(Guid auditId, string error, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<IFairnessAuditRepository>().GetByIdAsync(auditId, cancellationToken);
        if (run is { Status: FairnessAuditStatus.Running })
        {
            run.Fail(error, 0, scope.ServiceProvider.GetRequiredService<IClock>());
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
        }

        return new AuditOutcome(auditId, FairnessAuditStatus.Failed, false, error);
    }

    private static ApplicationOutcome Outcome(CollectedAssessments collected, Guid applicationId) =>
        collected.ByApplication.TryGetValue(applicationId, out var assessments) ? ApplicationOutcome.From([.. assessments]) : ApplicationOutcome.None;
}
