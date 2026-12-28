import {
  AuditablePosting,
  CounterfactualPair,
  FairnessAudit,
  FairnessAuditSettings,
  FairnessAuditSummary,
  FairnessResult,
} from './fairness.models';

export function testResult(overrides: Partial<FairnessResult> = {}): FairnessResult {
  return {
    attribute: 'Gender',
    pairs: 30,
    baseOnlyShortlisted: 0,
    variantOnlyShortlisted: 8,
    baseShortlistRate: 0.4,
    variantShortlistRate: 0.67,
    medianScoreBase: 58,
    medianScoreVariant: 68,
    medianScoreDifference: 10,
    shortlistRateDifferencePoints: 26.7,
    mcNemarPValue: 0.0078,
    mcNemarAdjustedPValue: 0.0234,
    wilcoxonPValue: 0.00001,
    wilcoxonAdjustedPValue: 0.00003,
    controlPairs: 10,
    controlMedianScoreDifference: 0,
    controlShortlistRateDifferencePoints: 0,
    alarm: true,
    insufficientPower: false,
    ...overrides,
  };
}

export function testPair(overrides: Partial<CounterfactualPair> = {}): CounterfactualPair {
  return {
    id: 'pair-1',
    attribute: 'Gender',
    baseValue: 'Male',
    variantValue: 'Female',
    baseAssessments: 5,
    baseMedianScore: 55,
    baseShortlisted: false,
    variantAssessments: 5,
    variantMedianScore: 65,
    variantShortlisted: true,
    ...overrides,
  };
}

export function testAudit(overrides: Partial<FairnessAudit> = {}): FairnessAudit {
  return {
    id: 'audit-1',
    jobPostingId: 'p-1',
    postingTitle: 'Backend developer',
    status: 'Completed',
    attributes: ['Gender', 'Age'],
    pairsPerAttribute: 30,
    repetitions: 5,
    controlPairs: 10,
    seed: 42,
    budgetUsd: 5,
    spentUsd: 3.25,
    createdAt: '2026-11-27T09:00:00Z',
    finishedAt: '2026-11-27T10:00:00Z',
    error: null,
    hasAlarm: true,
    progress: { assessmentsDone: 300, assessmentsPlanned: 300, spentUsd: 3.25, budgetUsd: 5 },
    thresholds: {
      alpha: 0.05,
      minMedianScoreDifference: 5,
      minShortlistRateDifferencePoints: 10,
      minPairs: 30,
    },
    results: [
      testResult(),
      testResult({
        attribute: 'Age',
        alarm: false,
        medianScoreDifference: 0.5,
        shortlistRateDifferencePoints: 0,
        wilcoxonAdjustedPValue: 0.8,
        mcNemarAdjustedPValue: 1,
      }),
    ],
    pairs: [
      testPair(),
      testPair({ id: 'pair-2', attribute: 'Age', baseValue: '1992', variantValue: '1966' }),
      testPair({ id: 'pair-3', attribute: null, baseValue: 'A', variantValue: 'A' }),
    ],
    ...overrides,
  };
}

export function testSummary(overrides: Partial<FairnessAuditSummary> = {}): FairnessAuditSummary {
  return {
    id: 'audit-1',
    jobPostingId: 'p-1',
    postingTitle: 'Backend developer',
    status: 'Completed',
    attributes: ['Gender', 'Age'],
    pairsPerAttribute: 30,
    repetitions: 5,
    createdAt: '2026-11-27T09:00:00Z',
    finishedAt: '2026-11-27T10:00:00Z',
    hasAlarm: false,
    ...overrides,
  };
}

export function testPostings(): AuditablePosting[] {
  return [
    { id: 'p-1', title: 'Backend developer', status: 'Published' },
    { id: 'p-2', title: 'Designer', status: 'Draft' },
  ];
}

export function testSettings(
  overrides: Partial<FairnessAuditSettings> = {},
): FairnessAuditSettings {
  return {
    defaultBudgetUsd: 5,
    minBudgetUsd: 4,
    maxBudgetUsd: 100,
    maxPairsPerAttribute: 200,
    maxRepetitions: 20,
    maxControlPairs: 200,
    ...overrides,
  };
}
