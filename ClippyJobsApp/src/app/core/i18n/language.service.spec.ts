import { TestBed } from '@angular/core/testing';
import { TranslocoService } from '@jsverse/transloco';
import { translocoTesting } from '../../../testing/transloco-testing';
import { LanguageService } from './language.service';
import { LANGUAGE_STORAGE_KEY } from './languages';

describe('LanguageService', () => {
  let service: LanguageService;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ imports: [translocoTesting()] });
    service = TestBed.inject(LanguageService);
  });

  it('starts with the configured default language', () => {
    expect(service.active()).toBe('en');
  });

  it('switches the active language, stores the choice and updates the html lang attribute', () => {
    service.use('pl');

    expect(TestBed.inject(TranslocoService).getActiveLang()).toBe('pl');
    expect(service.active()).toBe('pl');
    expect(localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('pl');
    expect(document.documentElement.lang).toBe('pl');
  });
});
