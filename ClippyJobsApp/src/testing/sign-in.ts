import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BrowserLocationService } from '../app/core/auth/browser-location.service';
import { PENDING_SIGN_IN_STORAGE_KEY } from '../app/core/auth/auth.service';

export const PENDING = { state: 'state-1', verifier: 'verifier-1' };
export const RETURN_URL = '/idp/connect/authorize?client_id=clippyjobs-app&state=state-1';

/** As if this tab had started a sign-in. */
export function rememberPendingSignIn() {
  sessionStorage.setItem(PENDING_SIGN_IN_STORAGE_KEY, JSON.stringify(PENDING));
}

/** Records the addresses the app sends the browser to instead of leaving the test page. */
export function spyOnBrowserLocation() {
  return vi
    .spyOn(TestBed.inject(BrowserLocationService), 'replace')
    .mockImplementation(() => undefined);
}

/** Waits for promises that Angular does not know about, then for the page. */
export async function settle(fixture: ComponentFixture<unknown>) {
  await new Promise((resolve) => setTimeout(resolve));
  await fixture.whenStable();
}
