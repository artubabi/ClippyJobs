using ClippyJobs.Core.Application.Screening;
using Microsoft.Extensions.Options;

namespace ClippyJobs.Api;

/// <summary>Periodically times out runs that never reported completion (arc42 6.6).</summary>
public sealed class ScreeningRunTimeoutService(
    IServiceScopeFactory scopeFactory,
    IOptions<ScreeningOptions> options,
    TimeProvider timeProvider,
    ILogger<ScreeningRunTimeoutService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutCheckIntervalSeconds));
        using var timer = new PeriodicTimer(interval, timeProvider);

        while (await WaitForNextTickAsync(timer, stoppingToken))
        {
            await CheckOnceAsync(stoppingToken);
        }
    }

    private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task CheckOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var timedOut = await scope.ServiceProvider.GetRequiredService<IStaleRunTimeouts>().TimeOutStaleRunsAsync(stoppingToken);
            if (timedOut > 0)
            {
                logger.LogWarning("Timed out {Count} stale screening run(s)", timedOut);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Checking for stale screening runs failed");
        }
    }
}
