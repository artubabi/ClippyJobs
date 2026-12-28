import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../../core/auth/auth.service';
import { loginErrorKey } from '../login-error';
import { SignInPageComponent } from '../sign-in-page/sign-in-page.component';

/** The identity provider sends the browser here with a code. An error needs a click: an automatic new try could loop. */
@Component({
  selector: 'app-callback',
  imports: [RouterLink, TranslocoPipe, SignInPageComponent],
  templateUrl: './callback.component.html',
  styleUrl: './callback.component.scss',
})
export class CallbackComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly params = inject(ActivatedRoute).snapshot.queryParams;

  protected readonly errorKey = signal<string | undefined>(undefined);

  constructor() {
    void this.complete();
  }

  private async complete() {
    try {
      await this.auth.completeSignIn(this.params);
    } catch (error) {
      this.errorKey.set(loginErrorKey(error, 'login.failed'));
      return;
    }

    const homeUrl = this.auth.homeUrl();
    if (homeUrl) {
      // "Back" must not return to the used code.
      await this.router.navigateByUrl(homeUrl, { replaceUrl: true });
      return;
    }

    // Without a role of this app there is no page to open. The session ends too, so that another account can sign in.
    await this.auth.logout();
    this.errorKey.set('login.noAccess');
  }
}
