import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { BrandComponent } from '../../shared/brand/brand.component';
import { LanguageSwitcherComponent } from '../../shared/language-switcher/language-switcher.component';
import { SheetComponent } from '../../shared/sheet/sheet.component';

@Component({
  selector: 'app-not-found',
  imports: [RouterLink, TranslocoPipe, BrandComponent, LanguageSwitcherComponent, SheetComponent],
  templateUrl: './not-found.component.html',
  styleUrl: './not-found.component.scss',
})
export class NotFoundComponent {}
