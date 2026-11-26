import { Component, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { SheetComponent } from '../sheet/sheet.component';

@Component({
  selector: 'app-placeholder-page',
  imports: [TranslocoPipe, SheetComponent],
  templateUrl: './placeholder-page.component.html',
  styleUrl: './placeholder-page.component.scss',
})
export class PlaceholderPageComponent {
  readonly titleKey = input.required<string>();
  readonly descriptionKey = input.required<string>();
}
