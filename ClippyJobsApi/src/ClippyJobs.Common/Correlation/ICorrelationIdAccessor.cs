namespace ClippyJobs.Common.Correlation;

public interface ICorrelationIdAccessor
{
    string? CorrelationId { get; }
}
