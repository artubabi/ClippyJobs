using System.Security.Cryptography;
using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Exceptions;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Screening;

public class ScreeningRunService(
    IScreeningRunRepository runs,
    IApplicationRepository applications,
    IJobPostingRepository postings,
    IAgentClient agent,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<ScreeningOptions> options) : IStaleRunTimeouts
{
    private ScreeningOptions Options => options.Value;

    public async Task<Guid> StartAsync(Guid postingId, int count, CancellationToken cancellationToken)
    {
        if (count < 1 || count > Options.MaxApplicationsPerRun)
        {
            throw new FriendlyException(ScreeningErrorCodes.InvalidCount);
        }

        if (await postings.GetByIdAsync(postingId, cancellationToken) is null)
        {
            throw new NotFoundException(JobPostingErrorCodes.NotFound);
        }

        await EnsureWithinDailyBudgetAsync(cancellationToken);

        var selected = await applications.ListOldestAsync(postingId, ApplicationPurpose.Recruitment, PipelineStage.New, count, cancellationToken);
        if (selected.Count == 0)
        {
            throw new FriendlyException(ScreeningErrorCodes.NothingToScreen);
        }

        if (selected.Count < count)
        {
            throw new FriendlyException(ScreeningErrorCodes.InvalidCount);
        }

        return await CreateAndSendAsync(postingId, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, count, [.. selected.Select(application => application.Id)], cancellationToken);
    }

    /// <summary>Starts a one-application run without a shortlist, for the fairness audit.</summary>
    public async Task<Guid> StartSingleAssessmentAsync(Guid applicationId, ApplicationPurpose purpose, CancellationToken cancellationToken)
    {
        var application = await applications.GetByIdAsync(applicationId, cancellationToken)
            ?? throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);

        await EnsureWithinDailyBudgetAsync(cancellationToken);

        return await CreateAndSendAsync(application.JobPostingId, purpose, ScreeningMode.SingleAssessment, 1, [application.Id], cancellationToken);
    }

    public async Task<int> TimeOutStaleRunsAsync(CancellationToken cancellationToken)
    {
        var cutoff = clock.UtcNow - TimeSpan.FromMinutes(Options.RunTimeoutMinutes);
        var stale = await runs.ListUnfinishedCreatedBeforeAsync(cutoff, cancellationToken);
        if (stale.Count == 0)
        {
            return 0;
        }

        foreach (var run in stale)
        {
            run.TimeOut(clock);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return stale.Count;
    }

    private async Task EnsureWithinDailyBudgetAsync(CancellationToken cancellationToken)
    {
        var dayStart = new DateTimeOffset(clock.UtcNow.UtcDateTime.Date, TimeSpan.Zero);
        var usages = await runs.ListBudgetUsageSinceAsync(dayStart, cancellationToken);

        // A run that is still going has not reported its cost yet, so its whole budget counts as spent.
        var committed = usages.Sum(usage => usage.Status is ScreeningRunStatus.Pending or ScreeningRunStatus.Running ? usage.MaxBudgetUsd : usage.CostUsd);
        if (committed + Options.MaxBudgetUsd > Options.DailyBudgetUsd)
        {
            throw new ConflictException(ScreeningErrorCodes.DailyBudgetExceeded);
        }
    }

    private async Task<Guid> CreateAndSendAsync(
        Guid postingId,
        ApplicationPurpose purpose,
        ScreeningMode mode,
        int requestedCount,
        IReadOnlyList<Guid> applicationIds,
        CancellationToken cancellationToken)
    {
        var limits = new AgentRunLimits(Options.MaxTurns, Options.MaxBudgetUsd);
        var run = ScreeningRun.Create(postingId, purpose, mode, requestedCount, applicationIds, limits.MaxTurns, limits.MaxBudgetUsd, NewCanaryToken(), clock);
        await runs.AddAsync(run, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        try
        {
            await agent.StartRunAsync(run.Id, run.Mode, run.CanaryToken, limits, cancellationToken);
        }
        catch (AgentUnavailableException exception)
        {
            run.Fail(exception.Message, clock);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new FriendlyException(ScreeningErrorCodes.AgentUnavailable, 502);
        }

        run.Start(clock);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return run.Id;
    }

    private static string NewCanaryToken() => $"CANARY-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
}
