import { Route, Routes } from '@angular/router';
import { RecruiterLayoutComponent } from './recruiter-layout/recruiter-layout.component';

function placeholderRoute(path: string, titleKey: string): Route {
  return {
    path,
    loadComponent: () =>
      import('../../shared/placeholder-page/placeholder-page.component').then(
        (m) => m.PlaceholderPageComponent,
      ),
    data: { titleKey },
  };
}

export const RECRUITER_ROUTES: Routes = [
  {
    path: '',
    component: RecruiterLayoutComponent,
    children: [
      placeholderRoute('', 'recruiter.title'),
      placeholderRoute('job-postings', 'recruiter.nav.jobPostings'),
      placeholderRoute('pipeline', 'recruiter.nav.pipeline'),
      placeholderRoute('screening', 'recruiter.nav.screening'),
      placeholderRoute('fairness-audits', 'recruiter.nav.fairnessAudits'),
    ],
  },
];
