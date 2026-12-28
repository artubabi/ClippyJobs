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
import { RECRUITER_HOME_URL } from '../../../core/auth/roles';
import { AreaHeaderComponent } from '../../../shared/area-header/area-header.component';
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
    AreaHeaderComponent,
    AssistantPanelComponent,
  ],
  templateUrl: './recruiter-layout.component.html',
  styleUrl: './recruiter-layout.component.scss',
})
export class RecruiterLayoutComponent {
  private readonly router = inject(Router);
  private readonly assistantButton =
    viewChild.required<ElementRef<HTMLButtonElement>>('assistantButton');

  protected readonly homeUrl = RECRUITER_HOME_URL;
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
  ];

  protected toggleAssistant() {
    this.assistant.open.update((open) => !open);
  }

  /** The focus returns to the button that opened the panel. */
  protected closeAssistant() {
    this.assistant.open.set(false);
    this.assistantButton().nativeElement.focus();
  }
}
