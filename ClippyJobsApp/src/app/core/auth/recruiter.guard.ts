import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { RECRUITER_LOGIN_URL, RECRUITER_ROLE } from './roles';

export const recruiterGuard: CanMatchFn = () =>
  inject(AuthService).hasRole(RECRUITER_ROLE) ||
  inject(Router).createUrlTree([RECRUITER_LOGIN_URL]);
