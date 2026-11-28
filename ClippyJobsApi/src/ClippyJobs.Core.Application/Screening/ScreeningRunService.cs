using System.Security.Cryptography;
using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Common.Abstractions.Exceptions;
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
    // One API instance serialises starts in process. Several instances would need a database lock (arc42 5.2.8, step 3).
    private static readonly SemaphoreSlim StartLock = new(1, 1);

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

        // Budget check, selection and the insert of the Pending run form one critical section, so two starts cannot pick the same applications.
        var run = await CreateSerialisedAsync(
            async () =>
            {
                var selected = await applications.ListOldestAsync(postingId, ApplicationPurpose.Recruitment, PipelineStage.New, count, cancellationToken);
                if (selected.Count == 0)
                {
                    throw new FriendlyException(ScreeningErrorCodes.NothingToScreen);
                }

                if (selected.Count < count)
                {
                    throw new FriendlyException(ScreeningErrorCodes.InvalidCount);
                }

                return NewRun(postingId, ApplicationPurpose.Recruitment, ScreeningMode.Shortlist, count, [.. selected.Select(application => application.Id)]);
            },
            cancellationToken);

        return await SendAsync(run);
    }

    /// <summary>Starts a one-application run without a shortlist, for the fairness audit.</summary>
    public async Task<Guid> StartSingleAssessmentAsync(Guid applicationId, ApplicationPurpose purpose, CancellationToken cancellationToken)
    {
        var application = await applications.GetByIdAsync(applicationId, cancellationToken)
            ?? throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);

        // The purpose decides who sees the run, so it must be the application's own.
        if (application.Purpose != purpose)
        {
            throw new NotFoundException(ScreeningErrorCodes.ApplicationNotFound);
        }

        var run = await CreateSerialisedAsync(() => Task.FromResult(NewRun(application.JobPostingId, purpose, ScreeningMode.SingleAssessment, 1, [application.Id])), cancellationToken);
        return await SendAsync(run);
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

        // Rule: see arc42 5.2.8, step 3.
        var committed = usages.Sum(usage => usage.Status is ScreeningRunStatus.Pending or ScreeningRunStatus.Running or ScreeningRunStatus.TimedOut
            ? Math.Max(usage.CostUsd, usage.MaxBudgetUsd)
            : usage.CostUsd);
        if (committed + Options.MaxBudgetUsd > Options.DailyBudgetUsd)
        {
            throw new ConflictException(ScreeningErrorCodes.DailyBudgetExceeded);
        }
    }

    private async Task<ScreeningRun> CreateSerialisedAsync(Func<Task<ScreeningRun>> select, CancellationToken cancellationToken)
    {
        await StartLock.WaitAsync(cancellationToken);
        try
        {
            await EnsureWithinDailyBudgetAsync(cancellationToken);
            var run = await select();
            await runs.AddAsync(run, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return run;
        }
        finally
        {
            StartLock.Release();
        }
    }

    private ScreeningRun NewRun(Guid postingId, ApplicationPurpose purpose, ScreeningMode mode, int requestedCount, IReadOnlyList<Guid> applicationIds) =>
        ScreeningRun.Create(postingId, purpose, mode, requestedCount, applicationIds, Options.MaxTurns, Options.MaxBudgetUsd, NewCanaryToken(), clock);

    // From here on the outcome must not depend on the browser still waiting, so the request's cancellation token is not used.
    private async Task<Guid> SendAsync(ScreeningRun run)
    {
        // Running first: the agent may call back within milliseconds and tool calls are only accepted while Running.
        run.Start(clock);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        try
        {
            await agent.StartRunAsync(run.Id, run.Mode, run.CanaryToken, new AgentRunLimits(run.MaxTurns, run.MaxBudgetUsd), CancellationToken.None);
        }
        catch (AgentUnavailableException exception)
        {
            run.Fail(exception.Message, clock);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            throw new FriendlyException(ScreeningErrorCodes.AgentUnavailable, 502);
        }

        return run.Id;
    }

    private static string NewCanaryToken() => $"CANARY-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
}
