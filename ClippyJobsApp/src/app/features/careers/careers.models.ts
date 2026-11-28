export type RequirementKind = 'Mandatory' | 'NiceToHave';

export interface PublicPostingSummary {
  id: string;
  title: string;
  description: string;
}

export interface PublicRequirement {
  description: string;
  kind: RequirementKind;
}

export interface PublicPosting extends PublicPostingSummary {
  requirements: PublicRequirement[];
}

export interface CvOption {
  cvName: string;
  alreadyApplied: boolean;
}

export interface ApplicationReceipt {
  referenceNumber: string;
}
