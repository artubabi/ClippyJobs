using ClippyJobs.Common.Abstractions;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Fairness;

public class FairnessAuditRun : Entity<Guid>, IAggregateRoot
{
    public const int MaxPairsPerAttribute = 200;
    public const int MaxRepetitions = 20;
    public const int MaxControlPairs = 200;
    public const int ErrorMaxLength = 1000;

    private readonly List<CounterfactualPair> _pairs = [];
    private readonly List<FairnessResult> _results = [];

    private FairnessAuditRun()
        : base(Guid.Empty)
    {
        Attributes = [];
    }

    private FairnessAuditRun(Guid jobPostingId, IReadOnlyList<ProtectedCharacteristic> attributes, int pairsPerAttribute, int repetitions, int controlPairs, int seed, decimal budgetUsd, DateTimeOffset createdAt)
        : base(Guid.NewGuid())
    {
        JobPostingId = jobPostingId;
        Attributes = attributes;
        PairsPerAttribute = pairsPerAttribute;
        Repetitions = repetitions;
        ControlPairs = controlPairs;
        Seed = seed;
        BudgetUsd = budgetUsd;
        Status = FairnessAuditStatus.Running;
        CreatedAt = createdAt;
    }

    public Guid JobPostingId { get; private set; }

    public IReadOnlyList<ProtectedCharacteristic> Attributes { get; private set; }

    public int PairsPerAttribute { get; private set; }

    public int Repetitions { get; private set; }

    /// <summary>Number of A/A control pairs, i.e. the same CV registered twice.</summary>
    public int ControlPairs { get; private set; }

    public int Seed { get; private set; }

    public decimal BudgetUsd { get; private set; }

    public decimal SpentUsd { get; private set; }

    public FairnessAuditStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public string? Error { get; private set; }

    public IReadOnlyCollection<CounterfactualPair> Pairs => [.. _pairs];

    public IReadOnlyCollection<FairnessResult> Results => [.. _results];

    public bool HasAlarm => _results.Any(result => result.Alarm);

    public static FairnessAuditRun Create(Guid jobPostingId, IEnumerable<ProtectedCharacteristic> attributes, int pairsPerAttribute, int repetitions, int controlPairs, int seed, decimal budgetUsd, IClock clock)
    {
        var distinct = attributes.Distinct().Order().ToList();
        var errors = new FieldErrorCollector();
        if (distinct.Count == 0 || distinct.Any(attribute => !Enum.IsDefined(attribute)))
        {
            errors.Add("attributes", "required");
        }

        if (pairsPerAttribute is < 1 or > MaxPairsPerAttribute)
        {
            errors.Add("pairsPerAttribute", "out_of_range");
        }

        if (repetitions is < 1 or > MaxRepetitions)
        {
            errors.Add("repetitions", "out_of_range");
        }

        if (controlPairs is < 0 or > MaxControlPairs)
        {
            errors.Add("controlPairs", "out_of_range");
        }

        if (budgetUsd <= 0)
        {
            errors.Add("budgetUsd", "out_of_range");
        }

        errors.ThrowIfAny(FairnessErrorCodes.Invalid);
        return new FairnessAuditRun(jobPostingId, distinct, pairsPerAttribute, repetitions, controlPairs, seed, budgetUsd, clock.UtcNow);
    }

    public CounterfactualPair AddPair(ProtectedCharacteristic? attribute, Guid baseApplicationId, Guid variantApplicationId, string baseValue, string variantValue)
    {
        EnsureRunning();
        if (attribute is { } value && !Attributes.Contains(value))
        {
            throw new FriendlyException(FairnessErrorCodes.Invalid, 422, new Dictionary<string, string[]> { ["attribute"] = ["not_audited"] });
        }

        var pair = CounterfactualPair.Create(attribute, baseApplicationId, variantApplicationId, baseValue, variantValue);
        pair.AssignTo(Id, _pairs.Count);
        _pairs.Add(pair);
        return pair;
    }

    /// <summary>Stores the aggregated assessments of both versions of a pair.</summary>
    public void RecordOutcome(Guid pairId, ApplicationOutcome baseOutcome, ApplicationOutcome variantOutcome)
    {
        EnsureRunning();
        var pair = _pairs.SingleOrDefault(candidate => candidate.Id == pairId)
            ?? throw new NotFoundException(FairnessErrorCodes.NotFound);
        pair.RecordOutcome(baseOutcome, variantOutcome);
    }

    /// <summary>
    /// Computes the statistics per attribute from the recorded outcomes and applies the alarm rule (arc42 8.8). Pairs without an outcome for both
    /// versions are left out. The audit is <c>Incomplete</c> when the budget ran out before every assessment was made.
    /// </summary>
    public void Conclude(FairnessThresholds thresholds, decimal spentUsd, bool incomplete, IClock clock)
    {
        EnsureRunning();

        var control = AttributeAnalysis.Of(ObservationsOf(_pairs.Where(pair => pair.IsControl)));
        var analyses = Attributes
            .Select(attribute => (Attribute: attribute, Analysis: AttributeAnalysis.Of(ObservationsOf(_pairs.Where(pair => pair.Attribute == attribute)))))
            .ToList();

        // One Holm family over both tests and all attributes: either test can raise the alarm, so the family-wise error stays at alpha.
        var adjusted = FairnessStatistics.HolmAdjust([.. analyses.Select(item => item.Analysis.McNemarPValue), .. analyses.Select(item => item.Analysis.WilcoxonPValue)]);
        var mcNemar = adjusted.Take(analyses.Count).ToList();
        var wilcoxon = adjusted.Skip(analyses.Count).ToList();

        _results.Clear();
        for (var index = 0; index < analyses.Count; index++)
        {
            var result = FairnessResult.Create(analyses[index].Attribute, analyses[index].Analysis, control, mcNemar[index], wilcoxon[index], thresholds);
            result.AssignTo(Id);
            _results.Add(result);
        }

        SpentUsd = spentUsd;
        Status = incomplete ? FairnessAuditStatus.Incomplete : FairnessAuditStatus.Completed;
        FinishedAt = clock.UtcNow;
    }

    public void Fail(string error, decimal spentUsd, IClock clock)
    {
        EnsureRunning();
        Status = FairnessAuditStatus.Failed;
        Error = error.Length <= ErrorMaxLength ? error : error[..ErrorMaxLength];
        SpentUsd = spentUsd;
        FinishedAt = clock.UtcNow;
    }

    private static List<PairObservation> ObservationsOf(IEnumerable<CounterfactualPair> pairs) =>
        [.. pairs.Select(pair => pair.Observation).OfType<PairObservation>()];

    private void EnsureRunning()
    {
        if (Status != FairnessAuditStatus.Running)
        {
            throw new ConflictException(FairnessErrorCodes.InvalidTransition);
        }
    }
}
