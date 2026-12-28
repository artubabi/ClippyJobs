import { Routes } from '@angular/router';
import { NotFoundComponent } from './features/not-found/not-found.component';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'careers' },
  {
    path: 'careers',
    loadChildren: () => import('./features/careers/careers.routes').then((m) => m.CAREERS_ROUTES),
  },
  {
    path: 'recruiter',
    loadChildren: () =>
      import('./features/recruiter/recruiter.routes').then((m) => m.RECRUITER_ROUTES),
  },
  {
    path: 'login',
    loadComponent: () => import('./features/login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'auth/callback',
    loadComponent: () =>
      import('./features/login/callback/callback.component').then((m) => m.CallbackComponent),
  },
  {
    path: 'auditor',
    loadChildren: () => import('./features/auditor/auditor.routes').then((m) => m.AUDITOR_ROUTES),
  },
  { path: '**', component: NotFoundComponent },
];
