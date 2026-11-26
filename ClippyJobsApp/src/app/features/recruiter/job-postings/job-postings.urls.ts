export const JOB_POSTINGS_URL = '/recruiter/job-postings';
export const NEW_JOB_POSTING_URL = `${JOB_POSTINGS_URL}/new`;

export function jobPostingUrl(id: string) {
  return `${JOB_POSTINGS_URL}/${id}`;
}
