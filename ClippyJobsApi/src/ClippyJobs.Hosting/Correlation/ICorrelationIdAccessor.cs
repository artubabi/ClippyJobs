namespace ClippyJobs.Hosting.Correlation;

/// <summary>Gives the correlation id of the current request, for outgoing HTTP calls and auditing.</summary>
public interface ICorrelationIdAccessor
{
    /// <summary>The correlation id of the current request, or <c>null</c> outside of a request.</summary>
    string? CorrelationId { get; }
}
