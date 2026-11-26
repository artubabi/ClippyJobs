import { TestBed } from '@angular/core/testing';
import { NotificationService } from '../../core/notifications/notification.service';
import { translocoTesting } from '../../../testing/transloco-testing';
import { NotificationHostComponent } from './notification-host.component';

describe('NotificationHostComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [NotificationHostComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(NotificationHostComponent);
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('shows nothing without notifications', async () => {
    const { element } = await render();

    expect(element.querySelectorAll('[role="alert"]')).toHaveLength(0);
  });

  it('shows a message with its correlation id', async () => {
    const { fixture, element } = await render();

    TestBed.inject(NotificationService).error('Something went wrong', 'abc-123');
    await fixture.whenStable();

    const alert = element.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('Something went wrong');
    expect(alert?.textContent).toContain('Reference: abc-123');
  });

  it('omits the reference when there is no correlation id', async () => {
    const { fixture, element } = await render();

    TestBed.inject(NotificationService).error('Too many requests');
    await fixture.whenStable();

    expect(element.querySelector('.reference')).toBeNull();
  });

  it('dismisses a notification', async () => {
    const { fixture, element } = await render();
    TestBed.inject(NotificationService).error('Gone soon');
    await fixture.whenStable();

    (element.querySelector('button') as HTMLButtonElement).click();
    await fixture.whenStable();

    expect(element.querySelectorAll('[role="alert"]')).toHaveLength(0);
  });
});
