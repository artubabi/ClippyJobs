import { Routes } from '@angular/router';

export const JOB_POSTINGS_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./list/job-postings-list.component').then((m) => m.JobPostingsListComponent),
  },
  {
    path: 'new',
    loadComponent: () =>
      import('./editor/job-posting-editor.component').then((m) => m.JobPostingEditorComponent),
  },
  {
    path: ':id',
    loadComponent: () =>
      import('./editor/job-posting-editor.component').then((m) => m.JobPostingEditorComponent),
  },
];
