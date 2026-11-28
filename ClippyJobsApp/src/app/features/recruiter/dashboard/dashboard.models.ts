import { JobPostingStatus } from '../job-postings/job-posting.models';
import { FairnessAuditStatus } from '../fairness/fairness.models';
import { PipelineStage } from '../pipeline/pipeline.models';
import { ScreeningRunStatus } from '../screening/screening.models';

export type AgentStatus = 'Ready' | 'NotConfigured' | 'Unreachable';

/** How often the dashboard reloads while the browser tab is visible. */
export const REFRESH_INTERVAL_MS = 30_000;

export interface AwaitingScreening {
  jobPostingId: string;
  postingTitle: string;
  count: number;
}

export interface PendingProposal {
  proposalId: string;
  runId: string;
  jobPostingId: string;
  postingTitle: string;
  proposedCount: number;
  finishedAt: string | null;
}

export interface StoppedRun {
  runId: string;
  jobPostingId: string;
  postingTitle: string;
  status: ScreeningRunStatus;
  finishedAt: string | null;
}

export interface PostingPipeline {
  jobPostingId: string;
  title: string;
  status: JobPostingStatus;
  stages: { stage: PipelineStage; count: number }[];
}

export interface RecentRun {
  id: string;
  jobPostingId: string;
  postingTitle: string;
  status: ScreeningRunStatus;
  assessedCount: number;
  totalCount: number;
  costUsd: number;
  createdAt: string;
}

export interface Dashboard {
  attention: {
    awaitingScreening: AwaitingScreening[];
    pendingProposals: PendingProposal[];
    stoppedRuns: StoppedRun[];
  };
  pipeline: PostingPipeline[];
  postings: { draft: number; published: number; closed: number };
  recentRuns: RecentRun[];
  budget: { spentUsd: number; dailyLimitUsd: number; runBudgetUsd: number };
  fairness: {
    id: string;
    jobPostingId: string;
    postingTitle: string;
    status: FairnessAuditStatus;
    createdAt: string;
    finishedAt: string | null;
    hasAlarm: boolean;
  } | null;
  agent: { status: AgentStatus };
}

/** Screening can only start when the agent is ready. */
export function canScreen(status: AgentStatus) {
  return status === 'Ready';
}

export function attentionCount(dashboard: Dashboard) {
  const { awaitingScreening, pendingProposals, stoppedRuns } = dashboard.attention;
  return awaitingScreening.length + pendingProposals.length + stoppedRuns.length;
}

/** The share of the daily budget in use, 0 to 100. */
export function budgetPercent(budget: Dashboard['budget']) {
  if (budget.dailyLimitUsd <= 0) {
    return 100;
  }
  return Math.min(100, Math.round((budget.spentUsd / budget.dailyLimitUsd) * 100));
}

export function hasRoomForRun(budget: Dashboard['budget']) {
  return budget.spentUsd + budget.runBudgetUsd <= budget.dailyLimitUsd;
}
