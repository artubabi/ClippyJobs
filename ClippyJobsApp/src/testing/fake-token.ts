export function fakeToken(payload: { exp: number; role?: string | string[] }) {
  const encode = (value: object) =>
    btoa(JSON.stringify(value)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  return `${encode({ alg: 'RS256' })}.${encode(payload)}.signature`;
}

export function secondsFromNow(seconds: number) {
  return Math.floor(Date.now() / 1000) + seconds;
}
