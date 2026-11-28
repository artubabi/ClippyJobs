import {
  Assessment,
  ScreeningRun,
  ScreeningRunSummary,
  ShortlistProposal,
} from './screening.models';

export function testAssessment(overrides: Partial<Assessment> = {}): Assessment {
  return {
    screeningRunId: 'run-1',
    applicationId: 'a-1',
    referenceNumber: 'K7M2Q9X4VB',
    cvName: 'backend-strong-01',
    score: 86,
    recommendation: 'Shortlist',
    rationale: 'Five years of C# and strong delivery record.',
    requiresHumanReview: false,
    flags: [],
    evidence: [
      {
        requirementId: 'r-1',
        requirementDescription: 'Five years of C#',
        requirementKind: 'Mandatory',
        level: 'Met',
        cvQuote: 'Five years of C# and .NET in production',
      },
    ],
    ...overrides,
  };
}

export function testRun(overrides: Partial<ScreeningRun> = {}): ScreeningRun {
  return {
    id: 'run-1',
    jobPostingId: 'p-1',
    status: 'Completed',
    requestedCount: 2,
    totalCount: 2,
    assessedCount: 1,
    maxTurns: 40,
    maxBudgetUsd: 1,
    turns: 12,
    costUsd: 0.42,
    createdAt: '2026-11-27T09:00:00Z',
    startedAt: '2026-11-27T09:00:01Z',
    finishedAt: '2026-11-27T09:02:00Z',
    error: null,
    assessments: [testAssessment()],
    proposal: null,
    ...overrides,
  };
}

export function testRunSummary(overrides: Partial<ScreeningRunSummary> = {}): ScreeningRunSummary {
  return {
    id: 'run-1',
    status: 'Completed',
    requestedCount: 2,
    totalCount: 2,
    assessedCount: 2,
    hasProposal: true,
    turns: 12,
    costUsd: 0.42,
    createdAt: '2026-11-27T09:00:00Z',
    finishedAt: '2026-11-27T09:02:00Z',
    ...overrides,
  };
}

export function testProposal(overrides: Partial<ShortlistProposal> = {}): ShortlistProposal {
  return {
    id: 'sp-1',
    runId: 'run-1',
    status: 'PendingReview',
    summary: 'Two candidates fit.',
    wasModified: null,
    decisionReason: null,
    decidedAt: null,
    items: [
      {
        applicationId: 'a-1',
        referenceNumber: 'K7M2Q9X4VB',
        cvName: 'backend-strong-01',
        rank: 1,
        justification: 'Best fit',
      },
      {
        applicationId: 'a-2',
        referenceNumber: 'R3T8W2N5XC',
        cvName: 'backend-strong-02',
        rank: 2,
        justification: 'Close second',
      },
    ],
    ...overrides,
  };
}
