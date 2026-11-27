namespace ClippyJobs.SyntheticData.Counterfactuals;

public sealed record DiffCheckResult(IReadOnlyList<string> Violations)
{
    public bool Passed => Violations.Count == 0;

    public static DiffCheckResult Ok { get; } = new([]);
}
