export const RECRUITER_ROLE = 'Recruiter';
export const AUDITOR_ROLE = 'Auditor';

export const PUBLIC_URL = '/careers';
export const LOGIN_URL = '/login';
export const CALLBACK_URL = '/auth/callback';
export const RECRUITER_HOME_URL = '/recruiter';
export const AUDITOR_HOME_URL = '/auditor';

/** The start page of a user, or undefined when none of the roles has an area in this app. */
export function homeUrlFor(roles: readonly string[]) {
  if (roles.includes(RECRUITER_ROLE)) {
    return RECRUITER_HOME_URL;
  }
  return roles.includes(AUDITOR_ROLE) ? AUDITOR_HOME_URL : undefined;
}
