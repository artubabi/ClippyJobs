namespace ClippyJobs.Core.Application.Screening;

public interface IStaleRunTimeouts
{
    /// <returns>The number of runs that were timed out.</returns>
    Task<int> TimeOutStaleRunsAsync(CancellationToken cancellationToken);
}
