import { isAllowedPage } from './assistant.models';

const ID = '6f1c2b9e-3d4a-4f5b-8c7d-1e2f3a4b5c6d';

describe('isAllowedPage', () => {
  it.each([
    '/recruiter',
    '/recruiter/job-postings',
    `/recruiter/job-postings/${ID}`,
    '/recruiter/pipeline',
    `/recruiter/pipeline?posting=${ID}`,
    `/recruiter/pipeline?posting=${ID}&application=${ID}`,
    '/recruiter/screening',
    `/recruiter/screening?posting=${ID}`,
    `/recruiter/screening/runs/${ID}`,
    '/recruiter/fairness-audits',
    `/recruiter/fairness-audits/${ID}`,
  ])('allows the recruiter route %s', (target) => {
    expect(isAllowedPage(target)).toBe(true);
  });

  it.each([
    'https://attacker.example/recruiter',
    '//attacker.example',
    'javascript:alert(1)',
    '/recruiter/../careers',
    '/recruiter/login',
    '/recruiter/job-postings/new',
    '/recruiter/pipeline?posting=x',
    `/recruiter/screening/runs/${ID}/x`,
    '/careers',
    ' /recruiter',
  ])('refuses %s', (target) => {
    expect(isAllowedPage(target)).toBe(false);
  });
});
