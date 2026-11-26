import { LANGUAGE_STORAGE_KEY, isLanguage, resolveInitialLanguage } from './languages';

describe('resolveInitialLanguage', () => {
  beforeEach(() => localStorage.clear());

  afterEach(() => vi.restoreAllMocks());

  function browserLanguage(language: string) {
    vi.spyOn(navigator, 'language', 'get').mockReturnValue(language);
  }

  it('uses Polish when the browser language starts with pl', () => {
    browserLanguage('pl-PL');

    expect(resolveInitialLanguage()).toBe('pl');
  });

  it('uses English for any other browser language', () => {
    browserLanguage('de-DE');

    expect(resolveInitialLanguage()).toBe('en');
  });

  it('prefers the stored choice over the browser language', () => {
    browserLanguage('pl-PL');
    localStorage.setItem(LANGUAGE_STORAGE_KEY, 'en');

    expect(resolveInitialLanguage()).toBe('en');
  });

  it('ignores an unsupported stored value', () => {
    browserLanguage('pl');
    localStorage.setItem(LANGUAGE_STORAGE_KEY, 'fr');

    expect(resolveInitialLanguage()).toBe('pl');
  });

  it('recognises supported languages only', () => {
    expect(isLanguage('en')).toBe(true);
    expect(isLanguage('pl')).toBe(true);
    expect(isLanguage('fr')).toBe(false);
    expect(isLanguage(null)).toBe(false);
  });
});
