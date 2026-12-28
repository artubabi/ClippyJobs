const RANDOM_BYTES = 32;

function base64Url(bytes: Uint8Array) {
  return btoa(String.fromCharCode(...bytes))
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/, '');
}

/** 256 random bits as 43 characters: a code verifier or a state. */
export function randomValue() {
  return base64Url(crypto.getRandomValues(new Uint8Array(RANDOM_BYTES)));
}

/** Browsers offer the hash only on HTTPS and on localhost. */
export function canHash() {
  return globalThis.crypto?.subtle !== undefined;
}

/** The S256 code challenge of RFC 7636. */
export async function codeChallenge(verifier: string) {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier));
  return base64Url(new Uint8Array(digest));
}
