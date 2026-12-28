import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom, timeout } from 'rxjs';
import { IDP_BASE_URL } from '../http/backend-urls';
import { NOTIFY_ON_ERROR } from '../http/notify-on-error';
import { NotificationService } from '../notifications/notification.service';
import { BrowserLocationService } from './browser-location.service';
import { canHash, codeChallenge, randomValue } from './pkce';
import {
  AUDITOR_HOME_URL,
  CALLBACK_URL,
  LOGIN_URL,
  PUBLIC_URL,
  RECRUITER_HOME_URL,
  homeUrlFor,
} from './roles';

export const TOKEN_STORAGE_KEY = 'clippyjobs.accessToken';

export const PENDING_SIGN_IN_STORAGE_KEY = 'clippyjobs.pendingSignIn';

const AUTHORIZATION_ENDPOINT = `${IDP_BASE_URL}/connect/authorize`;
const TOKEN_ENDPOINT = `${IDP_BASE_URL}/connect/token`;
const SIGN_IN_ENDPOINT = `${IDP_BASE_URL}/account/login`;
const SIGN_OUT_ENDPOINT = `${IDP_BASE_URL}/account/logout`;
const SIGN_OUT_TIMEOUT_MS = 5000;
const CLIENT_ID = 'clippyjobs-app';
const PROTECTED_AREAS = [RECRUITER_HOME_URL, AUDITOR_HOME_URL];

interface TokenResponse {
  access_token: string;
}

/** What this tab must remember between the start of a sign-in and the callback. */
interface PendingSignIn {
  state: string;
  verifier: string;
}

export interface CallbackParams {
  code?: string;
  state?: string;
  error?: string;
}

interface TokenPayload {
  exp: number;
  role?: string | string[];
}

interface Session {
  token: string;
  expiresAt: number;
  roles: string[];
}

function decodePayload(token: string): TokenPayload | undefined {
  try {
    const encoded = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    const payload = JSON.parse(atob(encoded)) as TokenPayload;
    return typeof payload.exp === 'number' ? payload : undefined;
  } catch {
    return undefined;
  }
}

function toSession(token: string): Session | undefined {
  const payload = decodePayload(token);
  if (!payload) {
    return undefined;
  }
  const expiresAt = payload.exp * 1000;
  if (expiresAt <= Date.now()) {
    return undefined;
  }
  return { token, expiresAt, roles: [payload.role ?? []].flat() };
}

function readPendingSignIn(): PendingSignIn | undefined {
  const stored = sessionStorage.getItem(PENDING_SIGN_IN_STORAGE_KEY);
  return stored ? (JSON.parse(stored) as PendingSignIn) : undefined;
}

/** The pages of the sign-in show their errors themselves. */
function quietly() {
  return { context: new HttpContext().set(NOTIFY_ON_ERROR, false) };
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly location = inject(BrowserLocationService);
  private readonly notifications = inject(NotificationService);
  private readonly transloco = inject(TranslocoService);
  private readonly session = signal<Session | undefined>(undefined);
  private expiryTimer: ReturnType<typeof setTimeout> | undefined;
  private signingOut: Promise<void> | undefined;

  readonly isAuthenticated = computed(() => this.session() !== undefined);
  readonly roles = computed(() => this.session()?.roles ?? []);
  readonly homeUrl = computed(() => homeUrlFor(this.roles()));
  readonly accessToken = computed(() => this.session()?.token);

  constructor() {
    const stored = sessionStorage.getItem(TOKEN_STORAGE_KEY);
    if (stored && !this.start(stored)) {
      sessionStorage.removeItem(TOKEN_STORAGE_KEY);
    }
  }

  /**
   * Sends the browser to the identity provider, which comes back with a code at once or asks for the password first.
   * Returns false when this browser cannot create a code challenge here; there is no weaker fallback.
   */
  async startSignIn() {
    if (!canHash()) {
      return false;
    }
    // Otherwise the session that is just ending would sign the user in again.
    await this.signingOut;

    const pending: PendingSignIn = { state: randomValue(), verifier: randomValue() };
    const query = new URLSearchParams({
      response_type: 'code',
      client_id: CLIENT_ID,
      redirect_uri: this.redirectUri(),
      state: pending.state,
      code_challenge: await codeChallenge(pending.verifier),
      code_challenge_method: 'S256',
    });
    sessionStorage.setItem(PENDING_SIGN_IN_STORAGE_KEY, JSON.stringify(pending));
    this.location.replace(`${AUTHORIZATION_ENDPOINT}?${query}`);
    return true;
  }

  /** Whether the URL is the authorization request that this tab has started. Anything else would be an open redirect. */
  isPendingRequest(url: string | undefined): url is string {
    const state = readPendingSignIn()?.state;
    if (!url || !state || !URL.canParse(url, this.location.origin)) {
      return false;
    }
    const target = new URL(url, this.location.origin);
    return (
      target.origin === this.location.origin &&
      target.pathname === AUTHORIZATION_ENDPOINT &&
      target.searchParams.get('state') === state
    );
  }

  /** Checks the password and then continues the authorization request (see {@link isPendingRequest}). */
  async signIn(login: string, password: string, returnUrl: string) {
    await firstValueFrom(this.http.post(SIGN_IN_ENDPOINT, { login, password }, quietly()));
    const target = new URL(returnUrl, this.location.origin);
    this.location.replace(target.pathname + target.search);
  }

  /** Redeems the code of the callback. Rejects when the callback does not belong to the sign-in this tab has started. */
  async completeSignIn({ code, state, error }: CallbackParams) {
    const pending = readPendingSignIn();
    sessionStorage.removeItem(PENDING_SIGN_IN_STORAGE_KEY);
    if (error || !code || !pending || state !== pending.state) {
      throw new Error('The callback does not match a started sign-in.');
    }

    const body = new URLSearchParams({
      grant_type: 'authorization_code',
      client_id: CLIENT_ID,
      redirect_uri: this.redirectUri(),
      code,
      code_verifier: pending.verifier,
    });
    const response = await firstValueFrom(
      this.http.post<TokenResponse>(TOKEN_ENDPOINT, body.toString(), {
        ...quietly(),
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      }),
    );
    if (!this.start(response.access_token)) {
      throw new Error('The access token is not usable.');
    }
  }

  /**
   * Drops the token at once and ends the session at the identity provider. The login page opens only after that,
   * because it would find the session and sign the user in again.
   */
  logout(): Promise<void> {
    this.dropToken();
    this.signingOut ??= this.endSession().finally(() => (this.signingOut = undefined));
    return this.signingOut;
  }

  hasRole(role: string) {
    return this.roles().includes(role);
  }

  /** The session has ended with the token. A call to the identity provider could only end a newer one, started in another tab. */
  private expire() {
    this.dropToken();
    if (this.isInProtectedArea()) {
      void this.router.navigateByUrl(LOGIN_URL);
    }
  }

  private dropToken() {
    clearTimeout(this.expiryTimer);
    this.session.set(undefined);
    sessionStorage.removeItem(TOKEN_STORAGE_KEY);
  }

  private isInProtectedArea() {
    return PROTECTED_AREAS.some((area) => this.router.url.startsWith(area));
  }

  private async endSession() {
    let ended = true;
    try {
      await firstValueFrom(
        this.http.post(SIGN_OUT_ENDPOINT, null, quietly()).pipe(timeout(SIGN_OUT_TIMEOUT_MS)),
      );
    } catch {
      ended = false;
      this.notifications.error(this.transloco.translate('login.signOutFailed'));
    }
    if (this.isInProtectedArea()) {
      // The login page would leave the app at once and take the message with it.
      await this.router.navigateByUrl(ended ? LOGIN_URL : PUBLIC_URL);
    }
  }

  private redirectUri() {
    return `${this.location.origin}${CALLBACK_URL}`;
  }

  private start(token: string) {
    const session = toSession(token);
    if (!session) {
      return false;
    }
    this.session.set(session);
    sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
    clearTimeout(this.expiryTimer);
    this.expiryTimer = setTimeout(() => this.expire(), session.expiresAt - Date.now());
    return true;
  }
}
