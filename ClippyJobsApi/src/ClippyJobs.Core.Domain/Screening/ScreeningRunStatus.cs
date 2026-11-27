namespace ClippyJobs.Core.Domain.Screening;

public enum ScreeningRunStatus
{
    Pending,
    Running,
    Completed,
    LimitExceeded,
    Failed,
    TimedOut,
}
