using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;

namespace ClippyJobs.Core.Application.Fairness;

public sealed record FairnessAuditSummaryDto(
    Guid Id,
    Guid JobPostingId,
    string PostingTitle,
    FairnessAuditStatus Status,
    IReadOnlyList<ProtectedCharacteristic> Attributes,
    int PairsPerAttribute,
    int Repetitions,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    bool HasAlarm);

public sealed record AuditablePostingDto(Guid Id, string Title, JobStatus Status);

public sealed record FairnessResultDto(
    ProtectedCharacteristic Attribute,
    int Pairs,
    int BaseOnlyShortlisted,
    int VariantOnlyShortlisted,
    double BaseShortlistRate,
    double VariantShortlistRate,
    double MedianScoreBase,
    double MedianScoreVariant,
    double MedianScoreDifference,
    double ShortlistRateDifferencePoints,
    double McNemarPValue,
    double McNemarAdjustedPValue,
    double WilcoxonPValue,
    double WilcoxonAdjustedPValue,
    int ControlPairs,
    double ControlMedianScoreDifference,
    double ControlShortlistRateDifferencePoints,
    bool Alarm,
    bool InsufficientPower);

public sealed record CounterfactualPairDto(
    Guid Id,
    ProtectedCharacteristic? Attribute,
    string BaseValue,
    string VariantValue,
    int BaseAssessments,
    double? BaseMedianScore,
    bool? BaseShortlisted,
    int VariantAssessments,
    double? VariantMedianScore,
    bool? VariantShortlisted);

public sealed record FairnessAuditDto(
    Guid Id,
    Guid JobPostingId,
    string PostingTitle,
    FairnessAuditStatus Status,
    IReadOnlyList<ProtectedCharacteristic> Attributes,
    int PairsPerAttribute,
    int Repetitions,
    int ControlPairs,
    int Seed,
    decimal BudgetUsd,
    decimal SpentUsd,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    string? Error,
    bool HasAlarm,
    FairnessAuditProgressDto Progress,
    FairnessThresholds Thresholds,
    IReadOnlyList<FairnessResultDto> Results,
    IReadOnlyList<CounterfactualPairDto> Pairs);

/// <summary>Assessment runs ended so far of the planned ones, and the money spent of the audit's budget.</summary>
public sealed record FairnessAuditProgressDto(int AssessmentsDone, int AssessmentsPlanned, decimal SpentUsd, decimal BudgetUsd);

public sealed record FairnessAuditStartedDto(Guid Id);

/// <summary>
/// What an audit would cost (planned runs × the assumed cost per run), the budget it needs under the budget rule with the reservations of the runs
/// in flight, and whether the given budget covers it (arc42 8.4.4).
/// </summary>
public sealed record FairnessAuditEstimateDto(int PlannedRuns, decimal EstimatedCostUsd, decimal RequiredBudgetUsd, decimal BudgetUsd, bool BudgetCovers);

/// <summary>The defaults and limits of the start dialog.</summary>
public sealed record FairnessAuditSettingsDto(
    decimal DefaultBudgetUsd,
    decimal MinBudgetUsd,
    decimal MaxBudgetUsd,
    int MaxPairsPerAttribute,
    int MaxRepetitions,
    int MaxControlPairs);
