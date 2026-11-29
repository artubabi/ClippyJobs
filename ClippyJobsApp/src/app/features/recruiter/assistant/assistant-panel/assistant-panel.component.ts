import {
  Component,
  ElementRef,
  afterNextRender,
  effect,
  inject,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router, RouterLink, UrlTree } from '@angular/router';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { AssistantChatService } from '../assistant-chat.service';
import { AssistantSource, EXAMPLE_AREAS, MAX_MESSAGE_LENGTH } from '../assistant.models';

const NARROW_SCREEN = '(width < 48rem)';

/** The assistant's side panel in the recruiter layout (arc42 5.5). Agent text is interpolated, never HTML. */
@Component({
  selector: 'app-assistant-panel',
  imports: [RouterLink, TranslocoPipe],
  templateUrl: './assistant-panel.component.html',
  styleUrl: './assistant-panel.component.scss',
  host: { '(keydown.escape)': 'close()' },
})
export class AssistantPanelComponent {
  private readonly router = inject(Router);
  private readonly transloco = inject(TranslocoService);
  private readonly input = viewChild.required<ElementRef<HTMLTextAreaElement>>('questionField');
  private readonly log = viewChild.required<ElementRef<HTMLElement>>('conversation');
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly chat = inject(AssistantChatService);
  protected readonly examples = EXAMPLE_AREAS;
  protected readonly maxLength = MAX_MESSAGE_LENGTH;
  protected readonly draft = signal('');

  readonly closed = output();

  constructor() {
    afterNextRender(() => this.input().nativeElement.focus());

    // A failed question goes back into the input, so it can be sent again.
    effect(() => {
      const failed = this.chat.failedQuestion();
      if (failed) {
        untracked(() => this.draft.set(failed));
      }
    });

    // New entries scroll into view. The input gets the focus back once an answer is in, but only
    // when the focus was in the panel (or fell to the body while the input was disabled): the
    // panel is not modal, and the live region announces the answer anyway.
    effect(() => {
      this.chat.entries();
      const pending = this.chat.pending();
      queueMicrotask(() => {
        const log = this.log().nativeElement;
        log.scrollTop = log.scrollHeight;
        const active = document.activeElement;
        const inPanel = active === document.body || this.host.nativeElement.contains(active);
        if (!pending && inPanel) {
          this.input().nativeElement.focus();
        }
      });
    });
  }

  protected urlOf(source: AssistantSource): UrlTree {
    return this.router.parseUrl(source.target);
  }

  protected send(event?: Event) {
    event?.preventDefault();
    if (this.chat.ask(this.draft())) {
      this.draft.set('');
    }
  }

  /** An example is asked in the language of the UI, like a typed question. */
  protected askExample(question: string) {
    this.chat.ask(this.transloco.translate(`assistant.examples.questions.${question}`));
  }

  protected onEnter(event: Event) {
    if (!(event as KeyboardEvent).shiftKey) {
      this.send(event);
    }
  }

  protected onInput(event: Event) {
    this.draft.set((event.target as HTMLTextAreaElement).value);
  }

  /** On a narrow screen the panel covers the page, so following a page link closes it. */
  protected followed() {
    if (window.matchMedia?.(NARROW_SCREEN).matches) {
      this.close();
    }
  }

  protected close() {
    this.closed.emit();
  }
}
