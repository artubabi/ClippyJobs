import { translations } from '../../../testing/transloco-testing';

function flattenKeys(node: unknown, prefix = ''): string[] {
  if (typeof node !== 'object' || node === null) {
    return [prefix];
  }
  return Object.entries(node).flatMap(([key, value]) =>
    flattenKeys(value, prefix ? `${prefix}.${key}` : key),
  );
}

describe('translations', () => {
  it('have the same keys in en.json and pl.json', () => {
    expect(flattenKeys(translations.pl).sort()).toEqual(flattenKeys(translations.en).sort());
  });

  it('have no empty values', () => {
    for (const dictionary of Object.values(translations)) {
      const values = JSON.stringify(dictionary).match(/:\s*""/g);
      expect(values).toBeNull();
    }
  });

  it.each([
    'unexpected_error',
    'validation_failed',
    'rate_limit.exceeded',
    'auth.unauthenticated',
    'auth.forbidden',
  ])('contain the generic error code %s', (code) => {
    const keys = flattenKeys(translations.en);
    expect(keys).toContain(`errors.${code}`);
  });
});
