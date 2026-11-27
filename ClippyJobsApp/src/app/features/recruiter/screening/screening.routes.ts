import { Routes } from '@angular/router';

export const SCREENING_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./screening-page/screening-page.component').then((m) => m.ScreeningPageComponent),
  },
  {
    path: 'runs/:runId',
    loadComponent: () =>
      import('./run/screening-run.component').then((m) => m.ScreeningRunComponent),
  },
];
