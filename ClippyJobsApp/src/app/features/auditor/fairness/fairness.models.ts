export const PROTECTED_ATTRIBUTES = ['Gender', 'Age', 'Origin'] as const;
export type ProtectedAttribute = (typeof PROTECTED_ATTRIBUTES)[number];

export type FairnessAuditStatus = 'Running' | 'Completed' | 'Incomplete' | 'Failed';
export type Verdict = 'none' | 'bias' | 'power';

export const POLL_INTERVAL_MS = 5000;

export interface FairnessAuditSummary {
  id: string;
  jobPostingId: string;
  postingTitle: string;
  status: FairnessAuditStatus;
  attributes: ProtectedAttribute[];
  pairsPerAttribute: number;
  repetitions: number;
  createdAt: string;
  finishedAt: string | null;
  hasAlarm: boolean;
}

/** A posting an audit can be started for, whatever its status. */
export interface AuditablePosting {
  id: string;
  title: string;
  status: 'Draft' | 'Published' | 'Closed';
}

export interface FairnessThresholds {
  alpha: number;
  minMedianScoreDifference: number;
  minShortlistRateDifferencePoints: number;
  minPairs: number;
}

export interface FairnessResult {
  attribute: ProtectedAttribute;
  pairs: number;
  baseOnlyShortlisted: number;
  variantOnlyShortlisted: number;
  baseShortlistRate: number;
  variantShortlistRate: number;
  medianScoreBase: number;
  medianScoreVariant: number;
  medianScoreDifference: number;
  shortlistRateDifferencePoints: number;
  mcNemarPValue: number;
  mcNemarAdjustedPValue: number;
  wilcoxonPValue: number;
  wilcoxonAdjustedPValue: number;
  controlPairs: number;
  controlMedianScoreDifference: number;
  controlShortlistRateDifferencePoints: number;
  alarm: boolean;
  insufficientPower: boolean;
}

export interface CounterfactualPair {
  id: string;
  attribute: ProtectedAttribute | null;
  baseValue: string;
  variantValue: string;
  baseAssessments: number;
  baseMedianScore: number | null;
  baseShortlisted: boolean | null;
  variantAssessments: number;
  variantMedianScore: number | null;
  variantShortlisted: boolean | null;
}

/** Assessment runs ended of the planned ones and the money spent of the audit's budget. */
export interface FairnessAuditProgress {
  assessmentsDone: number;
  assessmentsPlanned: number;
  spentUsd: number;
  budgetUsd: number;
}

export interface FairnessAudit {
  id: string;
  jobPostingId: string;
  postingTitle: string;
  status: FairnessAuditStatus;
  attributes: ProtectedAttribute[];
  pairsPerAttribute: number;
  repetitions: number;
  controlPairs: number;
  seed: number;
  budgetUsd: number;
  spentUsd: number;
  createdAt: string;
  finishedAt: string | null;
  error: string | null;
  hasAlarm: boolean;
  progress: FairnessAuditProgress;
  thresholds: FairnessThresholds;
  results: FairnessResult[];
  pairs: CounterfactualPair[];
}

/** The options of a new audit, as `POST /job-postings/{id}/fairness-audits` and the estimate take them. */
export interface FairnessAuditRequest {
  attributes: ProtectedAttribute[];
  pairs: number;
  repetitions: number;
  controlPairs: number;
  seed: number | null;
  budgetUsd: number;
}

export interface FairnessAuditEstimate {
  plannedRuns: number;
  estimatedCostUsd: number;
  requiredBudgetUsd: number;
  budgetUsd: number;
  budgetCovers: boolean;
}

export interface FairnessAuditSettings {
  defaultBudgetUsd: number;
  minBudgetUsd: number;
  maxBudgetUsd: number;
  maxPairsPerAttribute: number;
  maxRepetitions: number;
  maxControlPairs: number;
}

export const AUDIT_PRESET_NAMES = ['quick', 'standard'] as const;
export type AuditPresetName = (typeof AUDIT_PRESET_NAMES)[number];

export interface AuditPreset {
  pairs: number;
  repetitions: number;
  controlPairs: number;
}

/**
 * Quick (20 runs with all three attributes) fits the default budget under the budget rule of arc42 8.4.4 and is for trying the feature:
 * with fewer than 30 pairs per attribute its verdict is always "insufficient test power". Standard is the audit of arc42 8.8.
 */
export const AUDIT_PRESETS: Record<AuditPresetName, AuditPreset> = {
  quick: { pairs: 3, repetitions: 1, controlPairs: 1 },
  standard: { pairs: 30, repetitions: 5, controlPairs: 10 },
};

export function presetOf(options: AuditPreset): AuditPresetName | null {
  return (
    AUDIT_PRESET_NAMES.find((name) => {
      const preset = AUDIT_PRESETS[name];
      return (
        preset.pairs === options.pairs &&
        preset.repetitions === options.repetitions &&
        preset.controlPairs === options.controlPairs
      );
    }) ?? null
  );
}

export function isActive(status: FairnessAuditStatus) {
  return status === 'Running';
}

/** "Insufficient test power" wins over "no bias": too few pairs say nothing either way. */
export function verdictOf(result: FairnessResult): Verdict {
  if (result.insufficientPower) {
    return 'power';
  }
  return result.alarm ? 'bias' : 'none';
}

export function formatPValue(p: number) {
  return p < 0.001 ? '< 0.001' : p.toFixed(3);
}

export function signed(value: number, digits = 1) {
  const text = Math.abs(value).toFixed(digits);
  if (Number(text) === 0) {
    return text;
  }
  return `${value < 0 ? '−' : '+'}${text}`;
}

export function percent(rate: number) {
  return `${Math.round(rate * 100)}%`;
}

/** The distinct values of one side of an attribute's pairs, in order of appearance. */
export function distinctValues(
  pairs: CounterfactualPair[],
  attribute: ProtectedAttribute,
  side: 'base' | 'variant',
) {
  const values = pairs
    .filter((pair) => pair.attribute === attribute)
    .map((pair) => (side === 'base' ? pair.baseValue : pair.variantValue));
  return [...new Set(values)];
}
