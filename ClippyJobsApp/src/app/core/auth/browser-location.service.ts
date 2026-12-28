import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';

/** Leaves the app for another address of the same browser tab. A service, so that tests can replace it. */
@Injectable({ providedIn: 'root' })
export class BrowserLocationService {
  private readonly location = inject(DOCUMENT).location;

  get origin() {
    return this.location.origin;
  }

  /** Without a new history entry, so "Back" skips the steps of the sign-in. */
  replace(url: string) {
    this.location.replace(url);
  }
}
