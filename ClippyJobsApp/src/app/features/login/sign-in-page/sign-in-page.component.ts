import { Component } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { BrandComponent } from '../../../shared/brand/brand.component';
import { LanguageSwitcherComponent } from '../../../shared/language-switcher/language-switcher.component';
import { SheetComponent } from '../../../shared/sheet/sheet.component';

/** The frame of the pages of the sign-in: the top bar and a sheet with the title. */
@Component({
  selector: 'app-sign-in-page',
  imports: [TranslocoPipe, BrandComponent, LanguageSwitcherComponent, SheetComponent],
  templateUrl: './sign-in-page.component.html',
  styleUrl: './sign-in-page.component.scss',
})
export class SignInPageComponent {}
