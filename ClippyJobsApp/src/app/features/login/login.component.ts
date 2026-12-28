import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../core/auth/auth.service';
import { ApiError } from '../../core/http/api-error';
import { BrandComponent } from '../../shared/brand/brand.component';
import { LanguageSwitcherComponent } from '../../shared/language-switcher/language-switcher.component';
import { SheetComponent } from '../../shared/sheet/sheet.component';

const RATE_LIMITED_STATUS = 429;
const REJECTED_CREDENTIALS_STATUSES = [400, 401];

@Component({
  selector: 'app-login',
  imports: [
    ReactiveFormsModule,
    TranslocoPipe,
    BrandComponent,
    LanguageSwitcherComponent,
    SheetComponent,
  ],
  templateUrl: './login.component.html',
  styleUrl: './login.component.scss',
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    login: '',
    password: '',
  });
  protected readonly submitting = signal(false);
  protected readonly errorKey = signal<string | undefined>(undefined);

  protected submit() {
    const { login, password } = this.form.getRawValue();
    if (!login || !password) {
      this.errorKey.set('login.missingFields');
      return;
    }

    this.submitting.set(true);
    this.errorKey.set(undefined);
    this.auth.login(login, password).subscribe({
      next: () => this.openHomePage(),
      error: (error: unknown) => {
        this.submitting.set(false);
        this.errorKey.set(errorKeyFor(error));
      },
    });
  }

  private openHomePage() {
    const homeUrl = this.auth.homeUrl();
    if (homeUrl) {
      void this.router.navigateByUrl(homeUrl);
      return;
    }

    // A valid account without a role of this app has no page to open, so its token is dropped.
    this.auth.logout();
    this.submitting.set(false);
    this.errorKey.set('login.noAccess');
  }
}

function errorKeyFor(error: unknown) {
  if (error instanceof ApiError && error.status === RATE_LIMITED_STATUS) {
    return 'errors.rate_limit.exceeded';
  }
  if (error instanceof ApiError && REJECTED_CREDENTIALS_STATUSES.includes(error.status)) {
    return 'login.invalidCredentials';
  }
  return 'errors.unexpected_error';
}
