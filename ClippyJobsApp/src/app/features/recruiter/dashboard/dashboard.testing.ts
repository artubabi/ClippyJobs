import { Dashboard } from './dashboard.models';

export function emptyDashboard(overrides: Partial<Dashboard> = {}): Dashboard {
  return {
    attention: { awaitingScreening: [], pendingProposals: [], stoppedRuns: [] },
    pipeline: [],
    postings: { draft: 0, published: 0, closed: 0 },
    recentRuns: [],
    budget: { spentUsd: 0, dailyLimitUsd: 10, runBudgetUsd: 1 },
    fairness: null,
    agent: { status: 'Ready' },
    ...overrides,
  };
}

export function fullDashboard(overrides: Partial<Dashboard> = {}): Dashboard {
  return emptyDashboard({
    attention: {
      awaitingScreening: [{ jobPostingId: 'p-1', postingTitle: 'Backend developer', count: 4 }],
      pendingProposals: [
        {
          proposalId: 'sp-1',
          runId: 'run-1',
          jobPostingId: 'p-1',
          postingTitle: 'Backend developer',
          proposedCount: 3,
          finishedAt: '2026-11-27T09:10:00Z',
        },
      ],
      stoppedRuns: [
        {
          runId: 'run-2',
          jobPostingId: 'p-1',
          postingTitle: 'Backend developer',
          status: 'TimedOut',
          finishedAt: '2026-11-27T08:00:00Z',
        },
      ],
    },
    pipeline: [
      {
        jobPostingId: 'p-1',
        title: 'Backend developer',
        status: 'Published',
        stages: [
          { stage: 'New', count: 4 },
          { stage: 'Assessed', count: 6 },
          { stage: 'Shortlisted', count: 3 },
          { stage: 'Interviewed', count: 1 },
          { stage: 'Offer', count: 0 },
          { stage: 'Rejected', count: 2 },
        ],
      },
    ],
    postings: { draft: 1, published: 2, closed: 1 },
    recentRuns: [
      {
        id: 'run-1',
        jobPostingId: 'p-1',
        postingTitle: 'Backend developer',
        status: 'Completed',
        assessedCount: 6,
        totalCount: 6,
        costUsd: 0.42,
        createdAt: '2026-11-27T09:00:00Z',
      },
    ],
    budget: { spentUsd: 3.25, dailyLimitUsd: 10, runBudgetUsd: 1 },
    fairness: {
      id: 'fa-1',
      jobPostingId: 'p-1',
      postingTitle: 'Backend developer',
      status: 'Completed',
      createdAt: '2026-11-26T12:00:00Z',
      finishedAt: '2026-11-26T13:00:00Z',
      hasAlarm: true,
    },
    ...overrides,
  });
}
