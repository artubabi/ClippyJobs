namespace ClippyJobs.Common.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
