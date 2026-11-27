import { Routes } from '@angular/router';

export const FAIRNESS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./list/fairness-list.component').then((m) => m.FairnessListComponent),
  },
  {
    path: ':auditId',
    loadComponent: () =>
      import('./detail/fairness-detail.component').then((m) => m.FairnessDetailComponent),
  },
];
