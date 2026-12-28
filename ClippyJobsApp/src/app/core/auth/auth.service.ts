import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { map, tap } from 'rxjs';
import { IDP_BASE_URL } from '../http/backend-urls';
import { NOTIFY_ON_ERROR } from '../http/notify-on-error';
import { AUDITOR_HOME_URL, LOGIN_URL, RECRUITER_HOME_URL, homeUrlFor } from './roles';

export const TOKEN_STORAGE_KEY = 'clippyjobs.accessToken';

const TOKEN_ENDPOINT = `${IDP_BASE_URL}/connect/token`;
const PROTECTED_AREAS = [RECRUITER_HOME_URL, AUDITOR_HOME_URL];

interface TokenResponse {
  access_token: string;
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

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly session = signal<Session | undefined>(undefined);
  private expiryTimer: ReturnType<typeof setTimeout> | undefined;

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

  login(login: string, password: string) {
    const body = new URLSearchParams({ grant_type: 'password', username: login, password });

    return this.http
      .post<TokenResponse>(TOKEN_ENDPOINT, body.toString(), {
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
        context: new HttpContext().set(NOTIFY_ON_ERROR, false),
      })
      .pipe(
        tap((response) => this.start(response.access_token)),
        map(() => undefined),
      );
  }

  logout() {
    clearTimeout(this.expiryTimer);
    this.session.set(undefined);
    sessionStorage.removeItem(TOKEN_STORAGE_KEY);
    if (PROTECTED_AREAS.some((area) => this.router.url.startsWith(area))) {
      void this.router.navigateByUrl(LOGIN_URL);
    }
  }

  hasRole(role: string) {
    return this.roles().includes(role);
  }

  private start(token: string) {
    const session = toSession(token);
    if (!session) {
      return false;
    }
    this.session.set(session);
    sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
    clearTimeout(this.expiryTimer);
    this.expiryTimer = setTimeout(() => this.logout(), session.expiresAt - Date.now());
    return true;
  }
}
