namespace ClippyJobs.Core.Domain.Abstractions;

public sealed class ConcurrencyConflictException(Exception innerException)
    : Exception("The data was changed by another request.", innerException);
