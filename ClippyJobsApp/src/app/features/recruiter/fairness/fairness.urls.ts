export const FAIRNESS_URL = '/recruiter/fairness-audits';

export function fairnessAuditUrl(auditId: string) {
  return `${FAIRNESS_URL}/${auditId}`;
}
