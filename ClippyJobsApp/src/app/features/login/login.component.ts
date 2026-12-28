import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../core/auth/auth.service';
import { loginErrorKey } from './login-error';
import { SignInPageComponent } from './sign-in-page/sign-in-page.component';

/**
 * The identity provider sends the browser here for the password, with the address to continue at. Opened in any
 * other way, the page starts the sign-in itself: a user who is still signed in never sees the form.
 */
@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, TranslocoPipe, SignInPageComponent],
  templateUrl: './login.component.html',
  styleUrl: './login.component.scss',
})
export class LoginComponent {
  private readonly auth = inject(AuthService);

  protected readonly returnUrl = this.readReturnUrl();
  protected readonly form = inject(FormBuilder).nonNullable.group({
    login: '',
    password: '',
  });
  protected readonly submitting = signal(false);
  protected readonly errorKey = signal<string | undefined>(undefined);

  constructor() {
    if (!this.returnUrl) {
      void this.start();
    }
  }

  protected async submit() {
    const { login, password } = this.form.getRawValue();
    if (!login || !password) {
      this.errorKey.set('login.missingFields');
      return;
    }

    this.submitting.set(true);
    this.errorKey.set(undefined);
    try {
      // The browser leaves the page now, so the button stays disabled.
      await this.auth.signIn(login, password, this.returnUrl!);
    } catch (error) {
      this.submitting.set(false);
      this.errorKey.set(loginErrorKey(error, 'login.invalidCredentials'));
    }
  }

  private async start() {
    if (!(await this.auth.startSignIn())) {
      this.errorKey.set('login.unsupported');
    }
  }

  private readReturnUrl() {
    const url = inject(ActivatedRoute).snapshot.queryParamMap.get('returnUrl') ?? undefined;
    return this.auth.isPendingRequest(url) ? url : undefined;
  }
}
