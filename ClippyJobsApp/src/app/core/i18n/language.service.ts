import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoService } from '@jsverse/transloco';
import { LANGUAGE_STORAGE_KEY, Language, SUPPORTED_LANGUAGES } from './languages';

@Injectable({ providedIn: 'root' })
export class LanguageService {
  private readonly transloco = inject(TranslocoService);
  private readonly document = inject(DOCUMENT);

  readonly languages = SUPPORTED_LANGUAGES;
  readonly active = toSignal(this.transloco.langChanges$, {
    initialValue: this.transloco.getActiveLang(),
  });

  constructor() {
    this.transloco.langChanges$.subscribe((language) => {
      this.document.documentElement.lang = language;
    });
  }

  use(language: Language) {
    localStorage.setItem(LANGUAGE_STORAGE_KEY, language);
    this.transloco.setActiveLang(language);
  }
}
