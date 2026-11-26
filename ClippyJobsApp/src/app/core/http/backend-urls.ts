export const API_BASE_URL = '/api';
export const IDP_BASE_URL = '/idp';

export function isBackendRequest(url: string) {
  return url.startsWith(`${API_BASE_URL}/`) || url.startsWith(`${IDP_BASE_URL}/`);
}
