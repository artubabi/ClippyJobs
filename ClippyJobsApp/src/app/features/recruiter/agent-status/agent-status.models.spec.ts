import { canScreen } from './agent-status.models';

describe('agent status models', () => {
  it('can screen only with a ready agent', () => {
    expect(canScreen('Ready')).toBe(true);
    expect(canScreen('NotConfigured')).toBe(false);
    expect(canScreen('Unreachable')).toBe(false);
  });
});
