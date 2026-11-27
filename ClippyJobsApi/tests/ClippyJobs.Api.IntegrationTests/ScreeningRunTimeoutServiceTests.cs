using ClippyJobs.Api;
using ClippyJobs.Core.Application.Screening;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ClippyJobs.Api.IntegrationTests;

/// <summary>Signals when the service has created its timer. Since .NET 10 <c>StartAsync</c> returns before <c>ExecuteAsync</c> got that far.</summary>
internal sealed class SignallingTimeProvider : FakeTimeProvider
{
    private readonly TaskCompletionSource _timerCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task TimerCreated => _timerCreated.Task;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        _timerCreated.TrySetResult();
        return timer;
    }
}

public class ScreeningRunTimeoutServiceTests
{
    private sealed class FakeTimeouts : IStaleRunTimeouts
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public int FailuresLeft { get; set; }

        public Task<int> TimeOutStaleRunsAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("database unavailable");
            }

            return Task.FromResult(0);
        }
    }

    private static async Task WaitForAsync(Func<bool> condition, FakeTimeProvider time, TimeSpan step)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            timeout.Token.ThrowIfCancellationRequested();
            time.Advance(step);
            await Task.Delay(10, timeout.Token);
        }
    }

    private static (ScreeningRunTimeoutService Service, FakeTimeouts Timeouts, SignallingTimeProvider Time) Create(int intervalSeconds = 60)
    {
        var timeouts = new FakeTimeouts();
        var provider = new ServiceCollection().AddScoped<IStaleRunTimeouts>(_ => timeouts).BuildServiceProvider();
        var time = new SignallingTimeProvider();
        var service = new ScreeningRunTimeoutService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ScreeningOptions { TimeoutCheckIntervalSeconds = intervalSeconds }),
            time,
            NullLogger<ScreeningRunTimeoutService>.Instance);
        return (service, timeouts, time);
    }

    [Fact]
    public async Task Calls_the_service_once_per_tick_and_not_before()
    {
        var (service, timeouts, time) = Create();
        await service.StartAsync(CancellationToken.None);
        await time.TimerCreated.WaitAsync(TimeSpan.FromSeconds(10));

        time.Advance(TimeSpan.FromSeconds(59));
        await Task.Delay(100);
        Assert.Equal(0, timeouts.Calls);

        time.Advance(TimeSpan.FromSeconds(1));
        await WaitForAsync(() => timeouts.Calls >= 1, time, TimeSpan.Zero);
        Assert.Equal(1, timeouts.Calls);

        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Survives_an_exception_and_keeps_checking()
    {
        var (service, timeouts, time) = Create();
        timeouts.FailuresLeft = 1;
        await service.StartAsync(CancellationToken.None);

        await WaitForAsync(() => timeouts.Calls >= 2, time, TimeSpan.FromSeconds(30));

        Assert.True(timeouts.Calls >= 2);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Stops_promptly_on_shutdown()
    {
        var (service, _, _) = Create();
        await service.StartAsync(CancellationToken.None);

        await service.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
    }
}
