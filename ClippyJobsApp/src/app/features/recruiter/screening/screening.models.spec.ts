import { isActive, maxStartCount, progressPercent } from './screening.models';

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
});
