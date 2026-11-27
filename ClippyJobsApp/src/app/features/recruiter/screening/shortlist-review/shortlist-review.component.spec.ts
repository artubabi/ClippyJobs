import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { errorInterceptor } from '../../../../core/http/error.interceptor';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { Assessment, ShortlistProposal } from '../screening.models';
import { testAssessment, testProposal } from '../screening.testing';
import { ShortlistReviewComponent } from './shortlist-review.component';

describe('ShortlistReviewComponent', () => {
  let fixture: ComponentFixture<ShortlistReviewComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let decided: ReturnType<typeof vi.fn<() => void>>;

  const assessments = [
    testAssessment({ applicationId: 'a-1', score: 90, referenceNumber: 'K7M2Q9X4VB' }),
    testAssessment({ applicationId: 'a-2', score: 80, referenceNumber: 'R3T8W2N5XC' }),
    testAssessment({
      applicationId: 'a-3',
      score: 60,
      referenceNumber: 'Z9Y8X7W6VU',
      cvName: 'backend-weak-01',
      recommendation: 'Hold',
    }),
  ];

  async function render(
    proposal: ShortlistProposal = testProposal(),
    list: Assessment[] = assessments,
  ) {
    await TestBed.configureTestingModule({
      imports: [ShortlistReviewComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ShortlistReviewComponent);
    fixture.componentRef.setInput('proposal', proposal);
    fixture.componentRef.setInput('assessments', list);
    fixture.componentRef.setInput('postingId', 'p-1');
    decided = vi.fn<() => void>();
    fixture.componentInstance.decided.subscribe(decided);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  }

  afterEach(() => controller.verify());

  const box = (id: string) => element.querySelector<HTMLInputElement>(`#pick-${id}`)!;
  const button = (text: string) =>
    [...element.querySelectorAll<HTMLButtonElement>('button')].find((candidate) =>
      candidate.textContent?.includes(text),
    )!;

  async function click(target: HTMLElement) {
    target.click();
    await fixture.whenStable();
  }

  it('shows the ranked items with justification, summary, score and links', async () => {
    await render();

    expect(element.querySelector('.summary')?.textContent).toBe('Two candidates fit.');
    expect(element.querySelector('.proposal-status')?.textContent).toContain(
      'Waiting for your review',
    );
    const items = element.querySelectorAll('.ranking li');
    expect(items).toHaveLength(2);
    expect(items[0].textContent).toContain('K7M2Q9X4VB');
    expect(items[0].textContent).toContain('Best fit');
    expect(items[0].textContent).toContain('Score 90');
    expect(items[0].querySelector('a')?.getAttribute('href')).toContain('application=a-1');
    expect(items[0].querySelector('button.link')?.textContent).toContain('View assessment');
  });

  it('shows the justification and the summary as plain text', async () => {
    await render(
      testProposal({
        summary: '<script>alert(1)</script>Two fit.',
        items: [{ ...testProposal().items[0], justification: '<b>Best</b>' }],
      }),
    );

    expect(element.querySelector('.summary')?.textContent).toBe(
      '<script>alert(1)</script>Two fit.',
    );
    expect(element.querySelector('.summary script')).toBeNull();
    expect(element.querySelector('.justification b')).toBeNull();
  });

  it('pre-selects the proposed candidates and leaves the others unselected', async () => {
    await render();

    expect([box('a-1').checked, box('a-2').checked, box('a-3').checked]).toEqual([
      true,
      true,
      false,
    ]);
    expect(element.querySelector('.others-title')?.textContent).toContain('Other assessed');
    expect(element.querySelector('.selection')?.textContent).toContain('2 selected');
    expect(element.querySelector('.modified')).toBeNull();
  });

  it('tracks the selection and flags a difference from the proposal', async () => {
    await render();

    await click(box('a-2'));
    await click(box('a-3'));

    expect(element.querySelector('.selection')?.textContent).toContain('2 selected');
    expect(element.querySelector('.modified')?.textContent).toContain('Differs from the proposal');

    await click(box('a-3'));
    await click(box('a-2'));
    expect(element.querySelector('.modified')).toBeNull();
  });

  it('keeps the selection when the page polls and replaces the proposal object', async () => {
    await render();
    await click(box('a-2'));

    fixture.componentRef.setInput('proposal', testProposal());
    await fixture.whenStable();

    expect(box('a-2').checked).toBe(false);
  });

  it('cannot accept an empty selection', async () => {
    await render();

    await click(box('a-1'));
    await click(box('a-2'));

    expect(button('Accept selection').disabled).toBe(true);
  });

  it('accepts the selection after confirming and tells the page to reload', async () => {
    await render();
    await click(box('a-2'));
    await click(box('a-3'));

    await click(button('Accept selection'));
    expect(element.querySelector('[role="dialog"]')?.textContent).toContain(
      'differs from the proposal',
    );
    controller.expectNone('/api/shortlist-proposals/sp-1/accept');
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );

    const request = controller.expectOne('/api/shortlist-proposals/sp-1/accept');
    expect(request.request.body).toEqual({ applicationIds: ['a-1', 'a-3'] });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(decided).toHaveBeenCalledOnce();
    expect(element.querySelector('app-shortlist-dialog')).toBeNull();
  });

  it('dismisses with a reason', async () => {
    await render();

    await click(button('Dismiss'));
    const textarea = element.querySelector<HTMLTextAreaElement>('app-shortlist-dialog textarea')!;
    textarea.value = 'Wrong profile.';
    textarea.dispatchEvent(new Event('input'));
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );

    const request = controller.expectOne('/api/shortlist-proposals/sp-1/dismiss');
    expect(request.request.body).toEqual({ reason: 'Wrong profile.' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(decided).toHaveBeenCalledOnce();
  });

  it('does not dismiss without a reason', async () => {
    await render();

    await click(button('Dismiss'));
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );

    controller.expectNone('/api/shortlist-proposals/sp-1/dismiss');
    expect(element.querySelector('app-shortlist-dialog')).not.toBeNull();
  });

  it('cancelling the dialog sends nothing', async () => {
    await render();

    await click(button('Accept selection'));
    await click(element.querySelector<HTMLButtonElement>('app-shortlist-dialog button.secondary')!);

    expect(element.querySelector('app-shortlist-dialog')).toBeNull();
    expect(decided).not.toHaveBeenCalled();
  });

  it('keeps the dialog open when a decision fails and reloads when it was already decided', async () => {
    await render();
    await click(button('Accept selection'));
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );
    controller
      .expectOne('/api/shortlist-proposals/sp-1/accept')
      .flush({ code: 'x' }, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(element.querySelector('app-shortlist-dialog')).not.toBeNull();
    expect(decided).not.toHaveBeenCalled();

    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );
    controller
      .expectOne('/api/shortlist-proposals/sp-1/accept')
      .flush({ code: 'shortlist.already_decided' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('app-shortlist-dialog')).toBeNull();
    expect(decided).toHaveBeenCalledOnce();
  });

  it('keeps the selection and marks the candidate when an application was rejected meanwhile', async () => {
    await render();
    await click(button('Accept selection'));
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );
    controller.expectOne('/api/shortlist-proposals/sp-1/accept').flush(
      {
        code: 'pipeline.transition_not_allowed',
        errors: { 'applicationIds[1]': ['transition_not_allowed'] },
      },
      { status: 409, statusText: 'Conflict' },
    );
    await fixture.whenStable();

    expect(element.querySelector('app-shortlist-dialog')).toBeNull();
    expect(decided).not.toHaveBeenCalled();
    expect(box('a-1').checked).toBe(true);
    expect(element.querySelectorAll('.blocked')).toHaveLength(1);
    expect(box('a-2').closest('.pick')?.querySelector('.blocked')).not.toBeNull();

    await click(box('a-2'));

    expect(element.querySelector('.blocked')).toBeNull();
  });

  it('closes the dialog without reloading when an application changed concurrently', async () => {
    await render();
    await click(button('Accept selection'));
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );
    controller
      .expectOne('/api/shortlist-proposals/sp-1/accept')
      .flush({ code: 'pipeline.changed_concurrently' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('app-shortlist-dialog')).toBeNull();
    expect(decided).not.toHaveBeenCalled();
    expect(box('a-1').checked).toBe(true);
  });

  it('keeps the dialog for a run that is not finished', async () => {
    await render();
    await click(button('Accept selection'));
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );
    controller
      .expectOne('/api/shortlist-proposals/sp-1/accept')
      .flush({ code: 'shortlist.run_not_finished' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('app-shortlist-dialog')).not.toBeNull();
    expect(decided).not.toHaveBeenCalled();
  });

  it('moves focus to the decision once the reloaded proposal is decided', async () => {
    await render();
    await click(button('Accept selection'));
    await click(
      element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!,
    );
    controller
      .expectOne('/api/shortlist-proposals/sp-1/accept')
      .flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    fixture.componentRef.setInput(
      'proposal',
      testProposal({ status: 'Accepted', decidedAt: '2026-11-27T10:00:00Z' }),
    );
    await fixture.whenStable();

    expect(document.activeElement).toBe(element.querySelector('.decision'));
  });

  it('shows an accepted proposal read-only with a link to the pipeline', async () => {
    await render(
      testProposal({ status: 'Accepted', wasModified: true, decidedAt: '2026-11-27T10:00:00Z' }),
    );

    expect(element.querySelector('.decision')?.textContent).toContain('modified selection');
    expect(element.querySelector('.decision a')?.getAttribute('href')).toContain('posting=p-1');
    expect(element.querySelector('input[type="checkbox"]')).toBeNull();
    expect(element.querySelector('.actions')).toBeNull();
    expect(element.querySelectorAll('.ranking .rank')).toHaveLength(2);
  });

  it('shows a dismissed proposal with its reason', async () => {
    await render(testProposal({ status: 'Dismissed', decisionReason: 'Wrong profile.' }));

    expect(element.querySelector('.decision')?.textContent).toContain('You dismissed the proposal');
    expect(element.querySelector('.reason')?.textContent).toContain('Wrong profile.');
    expect(element.querySelector('.actions')).toBeNull();
  });

  it('explains an empty proposal and still offers a dismissal', async () => {
    await render(testProposal({ items: [] }));

    expect(element.querySelector('.empty-note')?.textContent).toContain('proposed no candidates');
    expect(button('Dismiss')).toBeDefined();
  });
});
