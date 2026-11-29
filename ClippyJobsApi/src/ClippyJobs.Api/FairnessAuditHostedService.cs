using ClippyJobs.Core.Application.Fairness;

namespace ClippyJobs.Api;

/// <summary>
/// Runs the fairness audits that <see cref="FairnessAuditService"/> hands over, one at a time, each in a new DI scope, so the actor of its changes is
/// <c>System</c> (arc42 5.2.10, 8.11). On start it ends the audits a previous process left <c>Running</c>. On shutdown it cancels the running audit,
/// which then ends <c>Incomplete</c>.
/// </summary>
public sealed class FairnessAuditHostedService(
    IServiceScopeFactory scopeFactory,
    FairnessAuditDispatcher dispatcher,
    ILogger<FairnessAuditHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await EndInterruptedAuditsAsync(stoppingToken);

        try
        {
            await foreach (var auditId in dispatcher.ReadAllAsync(stoppingToken))
            {
                await RunAsync(auditId, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task EndInterruptedAuditsAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var ended = await scope.ServiceProvider.GetRequiredService<FairnessAuditService>().EndInterruptedAsync(stoppingToken);
            if (ended > 0)
            {
                logger.LogWarning("Ended {Count} fairness audit(s) that a stopped API left running", ended);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Ending the interrupted fairness audits failed");
        }
    }

    private async Task RunAsync(Guid auditId, CancellationToken stoppingToken)
    {
        try
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, dispatcher.CancellationOf(auditId));
            await using var scope = scopeFactory.CreateAsyncScope();
            var outcome = await scope.ServiceProvider.GetRequiredService<FairnessAuditRunner>().RunAsync(auditId, cancellation.Token);
            logger.LogInformation("Fairness audit {AuditId} ended as {Status}", auditId, outcome.Status);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Fairness audit {AuditId} could not be run", auditId);
        }
        finally
        {
            dispatcher.Complete(auditId);
        }
    }
}
