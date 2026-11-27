using ClippyJobs.Core.Domain.Fairness;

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
    FairnessThresholds Thresholds,
    IReadOnlyList<FairnessResultDto> Results,
    IReadOnlyList<CounterfactualPairDto> Pairs);
