import {
  Component,
  ElementRef,
  OnInit,
  afterNextRender,
  inject,
  input,
  viewChild,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { SheetComponent } from '../../../shared/sheet/sheet.component';
import { CAREERS_URL, postingUrl } from '../careers.urls';

@Component({
  selector: 'app-application-done',
  imports: [RouterLink, TranslocoPipe, SheetComponent],
  templateUrl: './application-done.component.html',
  styleUrl: './application-done.component.scss',
})
export class ApplicationDoneComponent implements OnInit {
  private readonly router = inject(Router);

  readonly id = input.required<string>();

  protected readonly listUrl = CAREERS_URL;
  protected readonly referenceNumber: string | undefined;
  protected readonly postingTitle: string | undefined;
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  constructor() {
    const state = this.router.currentNavigation()?.extras.state;
    this.referenceNumber = state?.['referenceNumber'];
    this.postingTitle = state?.['postingTitle'];
    afterNextRender(() => this.heading()?.nativeElement.focus());
  }

  ngOnInit() {
    if (!this.referenceNumber) {
      void this.router.navigateByUrl(postingUrl(this.id()), { replaceUrl: true });
    }
  }
}
