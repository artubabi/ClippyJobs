export type AuditDescription =
  { kind: 'created' } | { kind: 'stageChanged'; from: string; to: string };

const CREATED = 'JobApplication created';
const STAGE_CHANGE = /JobApplication\.Stage: (\w+) → (\w+)/;

export function describeAuditAction(action: string): AuditDescription | undefined {
  if (action === CREATED) {
    return { kind: 'created' };
  }
  const change = STAGE_CHANGE.exec(action);
  return change ? { kind: 'stageChanged', from: change[1], to: change[2] } : undefined;
}
