using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Core.Application.Tests.Screening;

public class DailyBudgetServiceTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 27, 23, 30, 0, TimeSpan.FromHours(2));
    }

    private sealed class FakeRuns : IScreeningRunRepository
    {
        public List<RunBudgetUsage> Usages { get; } = [];

        public DateTimeOffset? RequestedSince { get; private set; }

        public Task<IReadOnlyList<RunBudgetUsage>> ListBudgetUsageSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
        {
            RequestedSince = since;
            return Task.FromResult<IReadOnlyList<RunBudgetUsage>>(Usages);
        }

        public Task<ScreeningRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(ScreeningRun aggregate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Remove(ScreeningRun aggregate) => throw new NotSupportedException();

        public Task<ScreeningRun?> GetByProposalIdAsync(Guid proposalId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ScreeningRun>> ListUnfinishedCreatedBeforeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private readonly FakeRuns _runs = new();
    private readonly DailyBudgetService _service;

    public DailyBudgetServiceTests() =>
        _service = new DailyBudgetService(_runs, new FakeClock(), Options.Create(new ScreeningOptions { DailyBudgetUsd = 10m, MaxBudgetUsd = 1m }));

    [Fact]
    public async Task Sums_what_the_runs_of_the_current_utc_day_commit()
    {
        _runs.Usages.AddRange(
        [
            new RunBudgetUsage(ScreeningRunStatus.Completed, 0.25m, 1m),
            new RunBudgetUsage(ScreeningRunStatus.Running, 0m, 1m),
            new RunBudgetUsage(ScreeningRunStatus.TimedOut, 2m, 1m),
        ]);

        var usage = await _service.GetTodayAsync(CancellationToken.None);

        Assert.Equal(new DailyBudgetUsage(3.25m, 10m, 1m), usage);
        Assert.Equal(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero), _runs.RequestedSince);
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(9.01, false)]
    public async Task A_new_run_fits_while_its_limit_stays_within_the_daily_budget(double committed, bool fits)
    {
        _runs.Usages.Add(new RunBudgetUsage(ScreeningRunStatus.Completed, (decimal)committed, 1m));

        var usage = await _service.GetTodayAsync(CancellationToken.None);

        Assert.Equal(fits, usage.HasRoomForRun);
    }
}
