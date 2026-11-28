import { Subscription } from 'rxjs';
import { visibleInterval } from './visible-interval';

describe('visibleInterval', () => {
  let ticks: number;
  let subscription: Subscription;

  function setVisibility(state: DocumentVisibilityState) {
    Object.defineProperty(document, 'visibilityState', { value: state, configurable: true });
    document.dispatchEvent(new Event('visibilitychange'));
  }

  beforeEach(() => {
    vi.useFakeTimers();
    ticks = 0;
  });

  afterEach(() => {
    subscription.unsubscribe();
    vi.useRealTimers();
    setVisibility('visible');
  });

  function start() {
    subscription = visibleInterval(document, 1000).subscribe(() => ticks++);
  }

  it('ticks at once and then every period while visible', () => {
    start();
    expect(ticks).toBe(1);

    vi.advanceTimersByTime(999);
    expect(ticks).toBe(1);
    vi.advanceTimersByTime(1);
    expect(ticks).toBe(2);
  });

  it('pauses while hidden and ticks at once when visible again', () => {
    start();
    setVisibility('hidden');
    vi.advanceTimersByTime(5000);
    expect(ticks).toBe(1);

    setVisibility('visible');
    expect(ticks).toBe(2);
  });

  it('ticks once when it starts hidden', () => {
    setVisibility('hidden');
    start();
    vi.advanceTimersByTime(5000);

    expect(ticks).toBe(1);
  });
});
