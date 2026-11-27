namespace ClippyJobs.Core.Application.Screening;

/// <summary>Limits of screening runs. Defaults and meaning: arc42 8.4.4.</summary>
public sealed class ScreeningOptions
{
    public decimal DailyBudgetUsd { get; set; } = 10m;

    public int MaxApplicationsPerRun { get; set; } = 50;

    public int MaxTurns { get; set; } = 40;

    public decimal MaxBudgetUsd { get; set; } = 1m;

    public int RunTimeoutMinutes { get; set; } = 15;

    public int TimeoutCheckIntervalSeconds { get; set; } = 60;
}
