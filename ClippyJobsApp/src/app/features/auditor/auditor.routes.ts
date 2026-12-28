import { Routes } from '@angular/router';
import { roleGuard } from '../../core/auth/role.guard';
import { AUDITOR_ROLE } from '../../core/auth/roles';
import { AuditorLayoutComponent } from './auditor-layout/auditor-layout.component';

export const AUDITOR_ROUTES: Routes = [
  {
    path: '',
    canMatch: [roleGuard(AUDITOR_ROLE)],
    component: AuditorLayoutComponent,
    children: [
      {
        path: '',
        pathMatch: 'full',
        loadComponent: () =>
          import('./fairness/list/fairness-list.component').then((m) => m.FairnessListComponent),
      },
      {
        path: 'fairness-audits/:auditId',
        loadComponent: () =>
          import('./fairness/detail/fairness-detail.component').then(
            (m) => m.FairnessDetailComponent,
          ),
      },
    ],
  },
];
