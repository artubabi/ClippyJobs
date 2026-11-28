import { Assessment, Recommendation } from '../screening/screening.models';

export const PIPELINE_STAGES = [
  'New',
  'Assessed',
  'Shortlisted',
  'Interviewed',
  'Offer',
  'Rejected',
] as const;

export type PipelineStage = (typeof PIPELINE_STAGES)[number];
export type ForwardStage = Extract<PipelineStage, 'Interviewed' | 'Offer'>;
export type UnshortlistTarget = Extract<PipelineStage, 'Assessed' | 'New'>;

/** The longest reason the API accepts for a rejection or a step back from the shortlist. */
export const REASON_MAX_LENGTH = 1000;

export interface AssessmentSummary {
  screeningRunId: string;
  score: number;
  recommendation: Recommendation;
  requiresHumanReview: boolean;
}

export interface PipelineItem {
  id: string;
  referenceNumber: string;
  cvName: string;
  stage: PipelineStage;
  submittedAt: string;
  flags: string[];
  latestAssessment: AssessmentSummary | null;
  hasAssessment: boolean;
}

export interface AuditEntry {
  actor: string;
  action: string;
  reason: string | null;
  occurredAt: string;
}

export interface ApplicationDetail {
  id: string;
  jobPostingId: string;
  referenceNumber: string;
  cvName: string;
  stage: PipelineStage;
  submittedAt: string;
  flags: string[];
  sanitizedText: string;
  rejectionReason: string | null;
  history: AuditEntry[];
  /** The latest assessment, the same one the card summarises as latestAssessment. */
  assessment: Assessment | null;
  hasAssessment: boolean;
}

export function canShortlist(stage: PipelineStage) {
  return stage === 'New' || stage === 'Assessed';
}

export function forwardStage(stage: PipelineStage): ForwardStage | undefined {
  if (stage === 'Shortlisted') {
    return 'Interviewed';
  }
  return stage === 'Interviewed' ? 'Offer' : undefined;
}

export function unshortlistTarget(
  stage: PipelineStage,
  hasAssessment: boolean,
): UnshortlistTarget | undefined {
  if (stage !== 'Shortlisted') {
    return undefined;
  }
  return hasAssessment ? 'Assessed' : 'New';
}

export function canReject(stage: PipelineStage) {
  return stage !== 'Offer' && stage !== 'Rejected';
}
