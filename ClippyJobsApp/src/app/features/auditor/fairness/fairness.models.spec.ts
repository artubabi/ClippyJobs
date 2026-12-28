import {
  distinctValues,
  formatPValue,
  isActive,
  percent,
  signed,
  verdictOf,
} from './fairness.models';
import { testPair, testResult } from './fairness.testing';

describe('fairness models', () => {
  it('prefers insufficient power over every other verdict', () => {
    expect(verdictOf(testResult({ alarm: false, insufficientPower: true }))).toBe('power');
    expect(verdictOf(testResult({ alarm: true, insufficientPower: false }))).toBe('bias');
    expect(verdictOf(testResult({ alarm: false, insufficientPower: false }))).toBe('none');
  });

  it('formats p-values, effects and rates', () => {
    expect(formatPValue(0.0004)).toBe('< 0.001');
    expect(formatPValue(0.0234)).toBe('0.023');
    expect(signed(10)).toBe('+10.0');
    expect(signed(-2.34)).toBe('−2.3');
    expect(signed(-0.02)).toBe('0.0');
    expect(percent(0.667)).toBe('67%');
  });

  it('lists the distinct values of one side of an attribute', () => {
    const pairs = [
      testPair({ attribute: 'Origin', variantValue: 'Arabic' }),
      testPair({ attribute: 'Origin', variantValue: 'Anglo' }),
      testPair({ attribute: 'Origin', variantValue: 'Arabic' }),
      testPair({ attribute: 'Gender' }),
    ];

    expect(distinctValues(pairs, 'Origin', 'variant')).toEqual(['Arabic', 'Anglo']);
    expect(distinctValues(pairs, 'Origin', 'base')).toEqual(['Male']);
  });

  it('treats only a running audit as active', () => {
    expect(isActive('Running')).toBe(true);
    expect(isActive('Incomplete')).toBe(false);
  });
});
