import { Route, Routes } from '@angular/router';
import { recruiterGuard } from '../../core/auth/recruiter.guard';
import { RecruiterLayoutComponent } from './recruiter-layout/recruiter-layout.component';

function placeholderRoute(path: string, titleKey: string, descriptionKey: string): Route {
  return {
    path,
    loadComponent: () =>
      import('../../shared/placeholder-page/placeholder-page.component').then(
        (m) => m.PlaceholderPageComponent,
      ),
    data: { titleKey, descriptionKey },
  };
}

export const RECRUITER_ROUTES: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: '',
    canMatch: [recruiterGuard],
    component: RecruiterLayoutComponent,
    children: [
      placeholderRoute('', 'recruiter.title', 'placeholders.dashboard'),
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
      {
        path: 'fairness-audits',
        loadChildren: () => import('./fairness/fairness.routes').then((m) => m.FAIRNESS_ROUTES),
      },
    ],
  },
];
