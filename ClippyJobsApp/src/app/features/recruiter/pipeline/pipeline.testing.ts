import { ApplicationDetail, PipelineItem } from './pipeline.models';

export function testItem(overrides: Partial<PipelineItem> = {}): PipelineItem {
  return {
    id: 'a-1',
    referenceNumber: 'K7M2Q9X4VB',
    cvName: 'backend-strong-01',
    stage: 'New',
    submittedAt: '2026-11-20T12:00:00Z',
    flags: [],
    latestAssessment: null,
    hasAssessment: false,
    ...overrides,
  };
}

export function testDetail(overrides: Partial<ApplicationDetail> = {}): ApplicationDetail {
  return {
    id: 'a-1',
    jobPostingId: 'p-1',
    referenceNumber: 'K7M2Q9X4VB',
    cvName: 'backend-strong-01',
    stage: 'New',
    submittedAt: '2026-11-20T12:00:00Z',
    flags: [],
    sanitizedText: 'Jane Doe\nSenior backend engineer',
    rejectionReason: null,
    history: [
      {
        actor: 'Candidate',
        action: 'JobApplication created',
        reason: null,
        occurredAt: '2026-11-20T12:00:00Z',
      },
    ],
    assessment: null,
    hasAssessment: false,
    ...overrides,
  };
}
