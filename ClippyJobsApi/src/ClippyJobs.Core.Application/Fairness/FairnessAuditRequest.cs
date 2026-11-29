using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Fairness;

namespace ClippyJobs.Core.Application.Fairness;

/// <summary>The options of one audit, as the start dialog sends them (arc42 5.2.10). Defaults of the standard audit: arc42 8.8.</summary>
public sealed record FairnessAuditRequest(
    IReadOnlyList<ProtectedCharacteristic>? Attributes,
    int Pairs,
    int Repetitions,
    int ControlPairs,
    int? Seed,
    decimal BudgetUsd)
{
    public const int DefaultPairs = 30;
    public const int DefaultRepetitions = 5;
    public const int DefaultControlPairs = 10;
    public const int DefaultSeed = 42;

    public int EffectiveSeed => Seed ?? DefaultSeed;

    public IReadOnlyList<ProtectedCharacteristic> DistinctAttributes => [.. (Attributes ?? []).Distinct().Order()];

    /// <summary>
    /// In-flight runs reserve their maximum (<c>Screening:MaxBudgetUsd</c>) each, so a budget below <c>MaxConcurrency</c> such reservations
    /// could not even start the first round of runs.
    /// </summary>
    public static decimal MinBudgetUsd(FairnessAuditOptions audit, ScreeningOptions screening) =>
        Math.Max(1, audit.MaxConcurrency) * screening.MaxBudgetUsd;

    /// <summary>Throws <c>422 fairness_audit.invalid_request</c> with the codes per field.</summary>
    public void Validate(FairnessAuditOptions audit, ScreeningOptions screening)
    {
        var errors = new FieldErrorCollector();
        if (Attributes is null || Attributes.Count == 0)
        {
            errors.Add("attributes", "required");
        }
        else if (Attributes.Any(attribute => !Enum.IsDefined(attribute)))
        {
            errors.Add("attributes", "invalid");
        }

        if (Pairs is < 1 or > FairnessAuditRun.MaxPairsPerAttribute)
        {
            errors.Add("pairs", "out_of_range");
        }

        if (Repetitions is < 1 or > FairnessAuditRun.MaxRepetitions)
        {
            errors.Add("repetitions", "out_of_range");
        }

        if (ControlPairs is < 0 or > FairnessAuditRun.MaxControlPairs)
        {
            errors.Add("controlPairs", "out_of_range");
        }

        if (Seed is < 0)
        {
            errors.Add("seed", "out_of_range");
        }

        if (BudgetUsd > audit.MaxBudgetUsd)
        {
            errors.Add("budgetUsd", "out_of_range");
        }
        else if (BudgetUsd < MinBudgetUsd(audit, screening))
        {
            errors.Add("budgetUsd", "below_reservation");
        }

        errors.ThrowIfAny(FairnessErrorCodes.InvalidRequest);
    }
}
