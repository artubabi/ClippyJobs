export const JOB_POSTING_STATUSES = ['Draft', 'Published', 'Closed'] as const;
export const REQUIREMENT_KINDS = ['Mandatory', 'NiceToHave'] as const;
export const REQUIREMENT_WEIGHTS = [1, 2, 3, 4, 5] as const;

export type JobPostingStatus = (typeof JOB_POSTING_STATUSES)[number];
export type RequirementKind = (typeof REQUIREMENT_KINDS)[number];

export const JOB_POSTING_LIMITS = {
  title: 200,
  description: 4000,
  requirementDescription: 500,
} as const;

export interface JobRequirement {
  id: string;
  description: string;
  kind: RequirementKind;
  weight: number;
}

export interface JobPostingSummary {
  id: string;
  title: string;
  status: JobPostingStatus;
  createdAt: string;
  publishedAt: string | null;
  closedAt: string | null;
  requirementCount: number;
}

export interface JobPosting {
  id: string;
  title: string;
  description: string;
  status: JobPostingStatus;
  createdAt: string;
  publishedAt: string | null;
  closedAt: string | null;
  requirements: JobRequirement[];
}

export interface JobPostingInput {
  title: string;
  description: string;
}

export interface RequirementInput {
  description: string;
  kind: RequirementKind;
  weight: number;
}
