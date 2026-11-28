import {
  PIPELINE_STAGES,
  canReject,
  canShortlist,
  forwardStage,
  unshortlistTarget,
} from './pipeline.models';

describe('pipeline stage rules', () => {
  it('offers shortlisting only for new and assessed applications', () => {
    expect(PIPELINE_STAGES.filter(canShortlist)).toEqual(['New', 'Assessed']);
  });

  it('offers one forward step from shortlisted and from interviewed only', () => {
    expect(PIPELINE_STAGES.map((stage) => [stage, forwardStage(stage)])).toEqual([
      ['New', undefined],
      ['Assessed', undefined],
      ['Shortlisted', 'Interviewed'],
      ['Interviewed', 'Offer'],
      ['Offer', undefined],
      ['Rejected', undefined],
    ]);
  });

  it('offers a step back only from shortlisted, to assessed or new by the assessment', () => {
    expect(PIPELINE_STAGES.filter((stage) => unshortlistTarget(stage, true))).toEqual([
      'Shortlisted',
    ]);
    expect(unshortlistTarget('Shortlisted', true)).toBe('Assessed');
    expect(unshortlistTarget('Shortlisted', false)).toBe('New');
  });

  it('offers rejection from every stage that is not final', () => {
    expect(PIPELINE_STAGES.filter(canReject)).toEqual([
      'New',
      'Assessed',
      'Shortlisted',
      'Interviewed',
    ]);
  });
});
