import { budgetPercent, canScreen, hasRoomForRun } from './dashboard.models';

describe('dashboard models', () => {
  it.each([
    [0, 10, 0],
    [3.25, 10, 33],
    [12, 10, 100],
    [1, 0, 100],
  ])('uses %s of %s USD as %s percent', (spentUsd, dailyLimitUsd, expected) => {
    expect(budgetPercent({ spentUsd, dailyLimitUsd, runBudgetUsd: 1 })).toBe(expected);
  });

  it.each([
    [9, true],
    [9.01, false],
  ])('fits another run after %s USD: %s', (spentUsd, expected) => {
    expect(hasRoomForRun({ spentUsd, dailyLimitUsd: 10, runBudgetUsd: 1 })).toBe(expected);
  });

  it('can screen only with a ready agent', () => {
    expect(canScreen('Ready')).toBe(true);
    expect(canScreen('NotConfigured')).toBe(false);
    expect(canScreen('Unreachable')).toBe(false);
  });
});
