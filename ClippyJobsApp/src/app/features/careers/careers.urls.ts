export const CAREERS_URL = '/careers';

export function postingUrl(id: string) {
  return `${CAREERS_URL}/${id}`;
}

export function applyUrl(id: string) {
  return `${postingUrl(id)}/apply`;
}

export function appliedUrl(id: string) {
  return `${applyUrl(id)}/done`;
}
