using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Infrastructure.Time;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
