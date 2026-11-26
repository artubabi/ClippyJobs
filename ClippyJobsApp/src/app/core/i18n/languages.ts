export const SUPPORTED_LANGUAGES = ['en', 'pl'] as const;

export type Language = (typeof SUPPORTED_LANGUAGES)[number];

export const LANGUAGE_STORAGE_KEY = 'clippyjobs.language';

export function isLanguage(value: string | null): value is Language {
  return SUPPORTED_LANGUAGES.some((language) => language === value);
}

export function resolveInitialLanguage(): Language {
  const stored = localStorage.getItem(LANGUAGE_STORAGE_KEY);
  if (isLanguage(stored)) {
    return stored;
  }
  return navigator.language.toLowerCase().startsWith('pl') ? 'pl' : 'en';
}
