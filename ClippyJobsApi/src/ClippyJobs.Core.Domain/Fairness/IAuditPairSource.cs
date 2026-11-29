namespace ClippyJobs.Core.Domain.Fairness;

/// <summary>
/// Builds the counterfactual and A/A pairs of an audit and adds them to the run (arc42 6.5). Implemented by <c>ClippyJobs.SyntheticData</c>, which
/// references Core, so Core reaches the CV generator and renderer through this port. <paramref name="save"/> stores the pairs built so far.
/// </summary>
public interface IAuditPairSource
{
    Task BuildPairsAsync(FairnessAuditRun run, Func<Task> save, CancellationToken cancellationToken);
}
