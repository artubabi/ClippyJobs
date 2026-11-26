import { JobPosting, JobPostingSummary, JobRequirement } from './job-posting.models';

export function testRequirement(overrides: Partial<JobRequirement> = {}): JobRequirement {
  return { id: 'r-1', description: 'Five years of C#', kind: 'Mandatory', weight: 5, ...overrides };
}

export function testPosting(overrides: Partial<JobPosting> = {}): JobPosting {
  return {
    id: 'p-1',
    title: 'Backend engineer',
    description: 'Builds the hiring platform',
    status: 'Draft',
    createdAt: '2026-11-20T12:00:00Z',
    publishedAt: null,
    closedAt: null,
    requirements: [],
    ...overrides,
  };
}

export function testSummary(overrides: Partial<JobPostingSummary> = {}): JobPostingSummary {
  return {
    id: 'p-1',
    title: 'Backend engineer',
    status: 'Draft',
    createdAt: '2026-11-20T12:00:00Z',
    publishedAt: null,
    closedAt: null,
    requirementCount: 2,
    ...overrides,
  };
}
