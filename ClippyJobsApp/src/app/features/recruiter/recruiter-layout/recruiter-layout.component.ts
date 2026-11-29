import { Component, ElementRef, inject, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  ActivatedRouteSnapshot,
  NavigationEnd,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { filter, map, startWith } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { BrandComponent } from '../../../shared/brand/brand.component';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { AssistantChatService } from '../assistant/assistant-chat.service';
import { AssistantPanelComponent } from '../assistant/assistant-panel/assistant-panel.component';

function isWide(snapshot: ActivatedRouteSnapshot): boolean {
  return (
    snapshot.data['wide'] === true || (snapshot.firstChild ? isWide(snapshot.firstChild) : false)
  );
}

@Component({
  selector: 'app-recruiter-layout',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    TranslocoPipe,
    BrandComponent,
    LanguageSwitcherComponent,
    AssistantPanelComponent,
  ],
  templateUrl: './recruiter-layout.component.html',
  styleUrl: './recruiter-layout.component.scss',
})
export class RecruiterLayoutComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly assistantButton =
    viewChild.required<ElementRef<HTMLButtonElement>>('assistantButton');

  protected readonly assistant = inject(AssistantChatService);

  protected readonly wide = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      startWith(undefined),
      map(() => isWide(this.router.routerState.snapshot.root)),
    ),
    { initialValue: false },
  );

  protected readonly navigation = [
    { path: '.', labelKey: 'recruiter.nav.dashboard', exact: true },
    { path: 'job-postings', labelKey: 'recruiter.nav.jobPostings', exact: false },
    { path: 'pipeline', labelKey: 'recruiter.nav.pipeline', exact: false },
    { path: 'screening', labelKey: 'recruiter.nav.screening', exact: false },
    { path: 'fairness-audits', labelKey: 'recruiter.nav.fairnessAudits', exact: false },
  ];

  protected toggleAssistant() {
    this.assistant.open.update((open) => !open);
  }

  /** The focus returns to the button that opened the panel. */
  protected closeAssistant() {
    this.assistant.open.set(false);
    this.assistantButton().nativeElement.focus();
  }

  protected signOut() {
    this.auth.logout();
  }
}
