import { describeAuditAction } from './audit-action';

describe('describeAuditAction', () => {
  it('recognises the creation of an application', () => {
    expect(describeAuditAction('JobApplication created')).toEqual({ kind: 'created' });
  });

  it('reads the stages out of a stage change, also when the reason changes with it', () => {
    expect(
      describeAuditAction(
        'JobApplication.Stage: New → Rejected; JobApplication.RejectionReason: null → Not a fit',
      ),
    ).toEqual({ kind: 'stageChanged', from: 'New', to: 'Rejected' });
  });

  it.each(['Assessed', 'New'])('recognises a step back from the shortlist to %s', (to) => {
    expect(describeAuditAction(`JobApplication.Stage: Shortlisted → ${to}`)).toEqual({
      kind: 'unshortlisted',
      to,
    });
  });

  it('keeps a forward move from the shortlist a stage change', () => {
    expect(describeAuditAction('JobApplication.Stage: Shortlisted → Interviewed')).toEqual({
      kind: 'stageChanged',
      from: 'Shortlisted',
      to: 'Interviewed',
    });
  });

  it('gives up on anything else so the raw text can be shown', () => {
    expect(describeAuditAction('JobApplication.Purpose: A → B')).toBeUndefined();
  });
});
