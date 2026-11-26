import { Component, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';

@Component({
  selector: 'app-placeholder-page',
  imports: [TranslocoPipe],
  templateUrl: './placeholder-page.component.html',
})
export class PlaceholderPageComponent {
  readonly titleKey = input.required<string>();
}
