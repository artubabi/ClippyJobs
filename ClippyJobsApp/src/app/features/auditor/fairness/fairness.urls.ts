import { AUDITOR_HOME_URL } from '../../../core/auth/roles';

export const FAIRNESS_URL = AUDITOR_HOME_URL;

export function fairnessAuditUrl(auditId: string) {
  return `${FAIRNESS_URL}/fairness-audits/${auditId}`;
}
