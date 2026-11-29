namespace ClippyJobs.Core.Application.Fairness;

/// <summary>Settings of the fairness audit (<c>FairnessAudit</c> section). Defaults and meaning: arc42 8.4.4 and 7.2.</summary>
public sealed class FairnessAuditOptions
{
    /// <summary>The budget the start dialog proposes.</summary>
    public decimal DefaultBudgetUsd { get; set; } = 5m;

    /// <summary>The highest budget a recruiter may give one audit.</summary>
    public decimal MaxBudgetUsd { get; set; } = 100m;

    /// <summary>Number of assessment runs in flight at the same time.</summary>
    public int MaxConcurrency { get; set; } = 4;

    public double PollIntervalSeconds { get; set; } = 2;

    /// <summary>How long to wait for one run before giving up on it. The API times stale runs out as well (arc42 5.2.8), so this is the second line of defence.</summary>
    public double RunWaitMinutes { get; set; } = 20;

    /// <summary>The audit fails when this many runs in a row cannot be started (the agent is not reachable or not configured).</summary>
    public int MaxConsecutiveStartFailures { get; set; } = 3;

    public TimeSpan PollInterval => TimeSpan.FromSeconds(PollIntervalSeconds);

    public TimeSpan RunWait => TimeSpan.FromMinutes(RunWaitMinutes);
}
