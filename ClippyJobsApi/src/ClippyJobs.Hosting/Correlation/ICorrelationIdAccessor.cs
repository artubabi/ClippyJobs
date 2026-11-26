namespace ClippyJobs.Hosting.Correlation;

public interface ICorrelationIdAccessor
{
    string? CorrelationId { get; }
}
