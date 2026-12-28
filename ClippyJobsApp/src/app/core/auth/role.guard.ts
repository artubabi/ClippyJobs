import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { LOGIN_URL } from './roles';

/** Lets users with the role in. Others go to their own start page, or to the login page when they have none. */
export function roleGuard(role: string): CanMatchFn {
  return () => {
    const auth = inject(AuthService);
    return auth.hasRole(role) || inject(Router).createUrlTree([auth.homeUrl() ?? LOGIN_URL]);
  };
}
