export const SCREENING_URL = '/recruiter/screening';

export function screeningRunUrl(runId: string) {
  return `${SCREENING_URL}/runs/${runId}`;
}
