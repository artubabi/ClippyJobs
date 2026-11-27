namespace ClippyJobs.Core.Domain.Abstractions;

public sealed class ConcurrencyConflictException(Exception innerException, IReadOnlyCollection<object>? conflictingEntities = null)
    : Exception("The data was changed by another request.", innerException)
{
    /// <summary>The entities whose row was changed by someone else, when the persistence layer can tell.</summary>
    public IReadOnlyCollection<object> ConflictingEntities { get; } = conflictingEntities ?? [];
}
