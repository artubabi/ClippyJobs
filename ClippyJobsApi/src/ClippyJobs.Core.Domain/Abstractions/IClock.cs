namespace ClippyJobs.Core.Domain.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
