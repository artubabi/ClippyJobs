import { Routes } from '@angular/router';
import { PublicLayoutComponent } from './public-layout/public-layout.component';

export const CAREERS_ROUTES: Routes = [
  {
    path: '',
    component: PublicLayoutComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./list/careers-list.component').then((m) => m.CareersListComponent),
      },
      {
        path: ':id',
        loadComponent: () =>
          import('./detail/posting-detail.component').then((m) => m.PostingDetailComponent),
      },
      {
        path: ':id/apply',
        loadComponent: () => import('./apply/apply.component').then((m) => m.ApplyComponent),
      },
      {
        path: ':id/apply/done',
        loadComponent: () =>
          import('./done/application-done.component').then((m) => m.ApplicationDoneComponent),
      },
    ],
  },
];
