import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError } from 'rxjs';
import { SheetComponent } from '../../../shared/sheet/sheet.component';
import { CareersApiService } from '../careers-api.service';
import { PublicPostingSummary } from '../careers.models';
import { postingUrl } from '../careers.urls';

@Component({
  selector: 'app-careers-list',
  imports: [RouterLink, TranslocoPipe, SheetComponent],
  templateUrl: './careers-list.component.html',
  styleUrl: './careers-list.component.scss',
})
export class CareersListComponent {
  private readonly api = inject(CareersApiService);

  protected readonly postings = signal<PublicPostingSummary[] | undefined>(undefined);
  protected readonly loadFailed = signal(false);

  constructor() {
    this.load();
  }

  protected load() {
    this.postings.set(undefined);
    this.loadFailed.set(false);
    this.api
      .listPostings()
      .pipe(
        catchError(() => {
          this.loadFailed.set(true);
          return EMPTY;
        }),
      )
      .subscribe((postings) => this.postings.set(postings));
  }

  protected url(id: string) {
    return postingUrl(id);
  }
}
