import { Component, inject, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../core/auth/auth.service';
import { BrandComponent } from '../brand/brand.component';
import { LanguageSwitcherComponent } from '../language-switcher/language-switcher.component';

/** The header of an area for signed-in users. Extra controls are projected in front of the language switcher. */
@Component({
  selector: 'app-area-header',
  imports: [TranslocoPipe, BrandComponent, LanguageSwitcherComponent],
  templateUrl: './area-header.component.html',
  styleUrl: './area-header.component.scss',
})
export class AreaHeaderComponent {
  private readonly auth = inject(AuthService);

  readonly homeUrl = input.required<string>();
  readonly titleKey = input.required<string>();

  protected signOut() {
    void this.auth.logout();
  }
}
