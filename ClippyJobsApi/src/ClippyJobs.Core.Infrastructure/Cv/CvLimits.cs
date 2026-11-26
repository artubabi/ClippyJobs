namespace ClippyJobs.Core.Infrastructure.Cv;

public sealed class CvLimits
{
    public int MaxSizeMb { get; set; } = 5;

    public int MaxPages { get; set; } = 10;

    public double ParseTimeoutSeconds { get; set; } = 10;

    public long MaxSizeBytes => MaxSizeMb * 1024L * 1024L;

    public TimeSpan ParseTimeout => TimeSpan.FromSeconds(ParseTimeoutSeconds);
}
