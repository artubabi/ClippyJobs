import { Routes } from '@angular/router';
import { roleGuard } from '../../core/auth/role.guard';
import { LOGIN_URL, RECRUITER_ROLE } from '../../core/auth/roles';
import { RecruiterLayoutComponent } from './recruiter-layout/recruiter-layout.component';

export const RECRUITER_ROUTES: Routes = [
  { path: 'login', redirectTo: LOGIN_URL },
  {
    path: '',
    canMatch: [roleGuard(RECRUITER_ROLE)],
    component: RecruiterLayoutComponent,
    children: [
      {
        path: '',
        pathMatch: 'full',
        data: { wide: true },
        loadComponent: () =>
          import('./dashboard/dashboard.component').then((m) => m.DashboardComponent),
      },
      {
        path: 'job-postings',
        loadChildren: () =>
          import('./job-postings/job-postings.routes').then((m) => m.JOB_POSTINGS_ROUTES),
      },
      {
        path: 'pipeline',
        data: { wide: true },
        loadComponent: () =>
          import('./pipeline/board/pipeline-board.component').then((m) => m.PipelineBoardComponent),
      },
      {
        path: 'screening',
        loadChildren: () => import('./screening/screening.routes').then((m) => m.SCREENING_ROUTES),
      },
    ],
  },
];
