import { testAssessment, testProposal } from './screening.testing';
import {
  isActive,
  maxStartCount,
  progressPercent,
  reviewRows,
  sameSelection,
} from './screening.models';

describe('screening models', () => {
  it.each([
    ['Pending', true],
    ['Running', true],
    ['Completed', false],
    ['LimitExceeded', false],
    ['Failed', false],
    ['TimedOut', false],
  ] as const)('treats %s as active: %s', (status, active) => {
    expect(isActive(status)).toBe(active);
  });

  it('caps the start count by the eligible applications and the per-run maximum', () => {
    expect(maxStartCount({ count: 3, maxPerRun: 50 })).toBe(3);
    expect(maxStartCount({ count: 80, maxPerRun: 50 })).toBe(50);
    expect(maxStartCount({ count: 0, maxPerRun: 50 })).toBe(0);
  });

  it('computes progress as a bounded percentage', () => {
    expect(progressPercent(1, 4)).toBe(25);
    expect(progressPercent(5, 4)).toBe(100);
    expect(progressPercent(0, 0)).toBe(0);
  });

  it('lists the proposed candidates first and the other assessed ones after them', () => {
    const assessments = [
      testAssessment({ applicationId: 'a-3', score: 70 }),
      testAssessment({ applicationId: 'a-1', score: 90 }),
    ];

    const { proposed, others } = reviewRows(testProposal(), assessments);

    expect(proposed.map((row) => [row.applicationId, row.rank])).toEqual([
      ['a-1', 1],
      ['a-2', 2],
    ]);
    expect(proposed[0].assessment?.score).toBe(90);
    expect(proposed[1].assessment).toBeUndefined();
    expect(others.map((row) => row.applicationId)).toEqual(['a-3']);
  });

  it('compares a selection with the proposal regardless of order', () => {
    expect(sameSelection(new Set(['a-2', 'a-1']), testProposal())).toBe(true);
    expect(sameSelection(new Set(['a-1']), testProposal())).toBe(false);
    expect(sameSelection(new Set(['a-1', 'a-2', 'a-3']), testProposal())).toBe(false);
  });
});
