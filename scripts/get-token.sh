#!/usr/bin/env bash
# Prints the access token of a user, for trying the API with curl. It signs in like the app:
# authorization code flow with PKCE (docs/arc42/06-runtime-view.md, 6.1).
# Usage: scripts/get-token.sh <login> <password>
# Needs: bash, curl, openssl and the running system. Certificates are checked with CURL_CA_BUNDLE,
# or with the CA of the running "app" container when it is not set.
set -euo pipefail

[[ $# -eq 2 ]] || { echo "Usage: $0 <login> <password>" >&2; exit 2; }

base="https://localhost:8443"
redirect_uri="$base/auth/callback"
client_id="clippyjobs-app"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

work="$(umask 077 && mktemp -d)"
trap 'rm -rf "$work"' EXIT

fail() { echo "$1" >&2; exit 1; }

base64url() { openssl base64 -A | tr '+/' '-_' | tr -d '='; }

json_string() {
  local value="${1//\\/\\\\}"
  printf '"%s"' "${value//\"/\\\"}"
}

if [[ -z "${CURL_CA_BUNDLE:-}" ]]; then
  (cd "$root" && docker compose cp app:/certs/ca.crt "$work/ca.crt" >/dev/null 2>&1) \
    || fail "The certificate of the CA cannot be read. Is the system running (docker compose up -d)?"
  export CURL_CA_BUNDLE="$work/ca.crt"
fi

verifier="$(openssl rand 32 | base64url)"
challenge="$(printf '%s' "$verifier" | openssl dgst -sha256 -binary | base64url)"
state="$(openssl rand 16 | base64url)"

# The password goes through standard input, so it is not in the arguments of curl
status="$(printf '{"login":%s,"password":%s}' "$(json_string "$1")" "$(json_string "$2")" \
  | curl -sS -o /dev/null -w '%{http_code}' -c "$work/cookies" -H 'Content-Type: application/json' \
    --data-binary @- "$base/idp/account/login")"
[[ "$status" == 204 ]] || fail "The sign-in failed (HTTP $status)."

location="$(curl -sS -o /dev/null -w '%{redirect_url}' -b "$work/cookies" -G "$base/idp/connect/authorize" \
  -d response_type=code -d "client_id=$client_id" --data-urlencode "redirect_uri=$redirect_uri" \
  -d "state=$state" -d "code_challenge=$challenge" -d code_challenge_method=S256)"
[[ "$location" == "$redirect_uri?"* && "$location" == *"state=$state"* ]] || fail "The identity provider gave no code."
code="$(sed -nE 's/.*[?&]code=([^&]+).*/\1/p' <<<"$location")"
[[ -n "$code" ]] || fail "The identity provider gave no code."

# The code is already URL-encoded
token="$(curl -sS "$base/idp/connect/token" -d grant_type=authorization_code -d "client_id=$client_id" \
  --data-urlencode "redirect_uri=$redirect_uri" -d "code=$code" -d "code_verifier=$verifier" \
  | tr -d '\n ' | sed -nE 's/.*"access_token":"([^"]+)".*/\1/p')"
[[ -n "$token" ]] || fail "The code was not accepted."
echo "$token"
