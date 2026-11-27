import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError, filter, switchMap, tap } from 'rxjs';
import { SheetComponent } from '../../../shared/sheet/sheet.component';
import { CareersApiService } from '../careers-api.service';
import { PublicPosting } from '../careers.models';
import { CAREERS_URL, applyUrl } from '../careers.urls';

@Component({
  selector: 'app-posting-detail',
  imports: [RouterLink, TranslocoPipe, SheetComponent],
  templateUrl: './posting-detail.component.html',
  styleUrl: './posting-detail.component.scss',
})
export class PostingDetailComponent {
  private readonly api = inject(CareersApiService);

  readonly id = input.required<string>();

  protected readonly listUrl = CAREERS_URL;
  protected readonly posting = signal<PublicPosting | undefined>(undefined);
  protected readonly unavailable = signal(false);
  protected readonly mandatory = computed(() =>
    (this.posting()?.requirements ?? []).filter((requirement) => requirement.kind === 'Mandatory'),
  );
  protected readonly niceToHave = computed(() =>
    (this.posting()?.requirements ?? []).filter((requirement) => requirement.kind === 'NiceToHave'),
  );

  constructor() {
    toObservable(this.id)
      .pipe(
        filter((id) => id.length > 0),
        tap(() => {
          this.posting.set(undefined);
          this.unavailable.set(false);
        }),
        switchMap((id) =>
          this.api.getPosting(id).pipe(
            catchError(() => {
              this.unavailable.set(true);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((posting) => this.posting.set(posting));
  }

  protected applyLink(id: string) {
    return applyUrl(id);
  }
}
