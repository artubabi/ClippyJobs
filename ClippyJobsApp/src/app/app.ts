import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { NotificationHostComponent } from './shared/notification-host/notification-host.component';

@Component({
  imports: [RouterOutlet, NotificationHostComponent],
  selector: 'app-root',
  templateUrl: './app.html',
})
export class App {}
