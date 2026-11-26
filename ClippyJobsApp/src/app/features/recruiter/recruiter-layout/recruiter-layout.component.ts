import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../../core/auth/auth.service';
import { BrandComponent } from '../../../shared/brand/brand.component';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';

@Component({
  selector: 'app-recruiter-layout',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    TranslocoPipe,
    BrandComponent,
    LanguageSwitcherComponent,
  ],
  templateUrl: './recruiter-layout.component.html',
  styleUrl: './recruiter-layout.component.scss',
})
export class RecruiterLayoutComponent {
  private readonly auth = inject(AuthService);

  protected readonly navigation = [
    { path: 'job-postings', labelKey: 'recruiter.nav.jobPostings' },
    { path: 'pipeline', labelKey: 'recruiter.nav.pipeline' },
    { path: 'screening', labelKey: 'recruiter.nav.screening' },
    { path: 'fairness-audits', labelKey: 'recruiter.nav.fairnessAudits' },
  ];

  protected signOut() {
    this.auth.logout();
  }
}
