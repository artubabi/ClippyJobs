import { PublicPosting, PublicPostingSummary } from './careers.models';

export function testSummary(overrides: Partial<PublicPostingSummary> = {}): PublicPostingSummary {
  return {
    id: 'p-1',
    title: 'Backend .NET Developer',
    description: 'Design, build and operate the APIs behind our hiring platform.',
    ...overrides,
  };
}

export function testPublicPosting(overrides: Partial<PublicPosting> = {}): PublicPosting {
  return {
    ...testSummary(),
    requirements: [
      { description: 'Commercial experience with C#', kind: 'Mandatory' },
      { description: 'Docker and containers', kind: 'NiceToHave' },
      { description: 'Designing and testing REST APIs', kind: 'Mandatory' },
    ],
    ...overrides,
  };
}
