import { Injectable, signal } from '@angular/core';

export interface Notification {
  id: number;
  message: string;
  correlationId?: string;
}

@Injectable({ providedIn: 'root' })
export class NotificationService {
  private nextId = 1;
  private readonly items = signal<Notification[]>([]);

  readonly notifications = this.items.asReadonly();

  error(message: string, correlationId?: string) {
    this.items.update((items) => [...items, { id: this.nextId++, message, correlationId }]);
  }

  dismiss(id: number) {
    this.items.update((items) => items.filter((item) => item.id !== id));
  }
}
