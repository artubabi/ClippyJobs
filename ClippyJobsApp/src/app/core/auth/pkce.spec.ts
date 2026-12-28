import { codeChallenge, randomValue } from './pkce';

describe('pkce', () => {
  it('computes the challenge of the example in RFC 7636, appendix B', async () => {
    expect(await codeChallenge('dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk')).toBe(
      'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM',
    );
  });

  it('creates different values of 43 characters that need no encoding', () => {
    const values = Array.from({ length: 50 }, randomValue);

    expect(new Set(values).size).toBe(50);
    expect(values.every((value) => /^[A-Za-z0-9_-]{43}$/.test(value))).toBe(true);
  });
});
