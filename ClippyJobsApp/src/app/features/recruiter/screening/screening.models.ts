import { RequirementKind } from '../job-postings/job-posting.models';

export const SCREENING_RUN_STATUSES = [
  'Pending',
  'Running',
  'Completed',
  'LimitExceeded',
  'Failed',
  'TimedOut',
] as const;
export type ScreeningRunStatus = (typeof SCREENING_RUN_STATUSES)[number];

export type Recommendation = 'Shortlist' | 'Hold' | 'NotRecommended';
export type EvidenceLevel = 'Met' | 'Partial' | 'NotMet';
export type ProposalStatus = 'PendingReview' | 'Accepted' | 'Dismissed';

export const POLL_INTERVAL_MS = 3000;
/** How often a failed poll is repeated before the page shows an error. */
export const POLL_RETRIES = 3;

export interface EligibleCount {
  count: number;
  maxPerRun: number;
}

export interface ScreeningRunSummary {
  id: string;
  status: ScreeningRunStatus;
  requestedCount: number;
  totalCount: number;
  assessedCount: number;
  hasProposal: boolean;
  turns: number;
  costUsd: number;
  createdAt: string;
  finishedAt: string | null;
}

export interface Evidence {
  requirementId: string;
  requirementDescription: string;
  requirementKind: RequirementKind | null;
  level: EvidenceLevel;
  cvQuote: string;
}

export interface Assessment {
  screeningRunId: string;
  applicationId: string;
  referenceNumber: string;
  cvName: string;
  score: number;
  recommendation: Recommendation;
  rationale: string;
  requiresHumanReview: boolean;
  flags: string[];
  evidence: Evidence[];
}

export interface ShortlistItem {
  applicationId: string;
  referenceNumber: string;
  cvName: string;
  rank: number;
  justification: string;
}

export const SHORTLIST_REASON_MAX_LENGTH = 1000;

export interface ShortlistProposal {
  id: string;
  runId: string;
  status: ProposalStatus;
  summary: string;
  /** Null until the proposal is accepted. */
  wasModified: boolean | null;
  /** The reason of a dismissal. */
  decisionReason: string | null;
  decidedAt: string | null;
  items: ShortlistItem[];
}

export interface ScreeningRun {
  id: string;
  jobPostingId: string;
  status: ScreeningRunStatus;
  requestedCount: number;
  totalCount: number;
  assessedCount: number;
  maxTurns: number;
  maxBudgetUsd: number;
  turns: number;
  costUsd: number;
  createdAt: string;
  startedAt: string | null;
  finishedAt: string | null;
  error: string | null;
  assessments: Assessment[];
  proposal: ShortlistProposal | null;
}

export function isActive(status: ScreeningRunStatus) {
  return status === 'Pending' || status === 'Running';
}

/** The most CVs the recruiter can start: what is waiting, capped by the per-run maximum. */
export function maxStartCount(eligible: EligibleCount) {
  return Math.max(0, Math.min(eligible.count, eligible.maxPerRun));
}

export function progressPercent(assessed: number, total: number) {
  return total <= 0 ? 0 : Math.min(100, Math.round((assessed / total) * 100));
}

/** The proposed candidates first, in the assistant's ranking, then the other assessed ones best first. */
export function reviewRows(proposal: ShortlistProposal, assessments: Assessment[]) {
  const byApplication = new Map(
    assessments.map((assessment) => [assessment.applicationId, assessment]),
  );
  const proposed = proposal.items.map((item) => ({
    applicationId: item.applicationId,
    referenceNumber: item.referenceNumber,
    cvName: item.cvName,
    rank: item.rank as number | null,
    justification: item.justification as string | null,
    assessment: byApplication.get(item.applicationId),
  }));
  const proposedIds = new Set(proposal.items.map((item) => item.applicationId));
  const others = assessments
    .filter((assessment) => !proposedIds.has(assessment.applicationId))
    .map((assessment) => ({
      applicationId: assessment.applicationId,
      referenceNumber: assessment.referenceNumber,
      cvName: assessment.cvName,
      rank: null,
      justification: null,
      assessment,
    }));
  return { proposed, others };
}

export function sameSelection(selected: ReadonlySet<string>, proposal: ShortlistProposal) {
  return (
    selected.size === proposal.items.length &&
    proposal.items.every((item) => selected.has(item.applicationId))
  );
}
