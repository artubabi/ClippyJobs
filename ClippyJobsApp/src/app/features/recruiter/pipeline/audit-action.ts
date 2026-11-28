export type AuditDescription =
  | { kind: 'created' }
  | { kind: 'stageChanged'; from: string; to: string }
  | { kind: 'unshortlisted'; to: string };

const CREATED = 'JobApplication created';
const STAGE_CHANGE = /JobApplication\.Stage: (\w+) → (\w+)/;

export function describeAuditAction(action: string): AuditDescription | undefined {
  if (action === CREATED) {
    return { kind: 'created' };
  }
  const change = STAGE_CHANGE.exec(action);
  if (!change) {
    return undefined;
  }
  const [, from, to] = change;
  return from === 'Shortlisted' && (to === 'Assessed' || to === 'New')
    ? { kind: 'unshortlisted', to }
    : { kind: 'stageChanged', from, to };
}
