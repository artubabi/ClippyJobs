import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { AUDITOR_HOME_URL } from '../../../core/auth/roles';
import { AreaHeaderComponent } from '../../../shared/area-header/area-header.component';

@Component({
  selector: 'app-auditor-layout',
  imports: [RouterOutlet, AreaHeaderComponent],
  templateUrl: './auditor-layout.component.html',
  styleUrl: './auditor-layout.component.scss',
})
export class AuditorLayoutComponent {
  protected readonly homeUrl = AUDITOR_HOME_URL;
}
