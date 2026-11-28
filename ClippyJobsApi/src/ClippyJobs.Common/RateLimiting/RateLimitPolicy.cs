namespace ClippyJobs.Common.RateLimiting;

public sealed record RateLimitPolicy(string Name, int TokenLimit, int TokensPerPeriod, int ReplenishmentPeriodSeconds);
