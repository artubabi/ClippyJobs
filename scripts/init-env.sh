#!/usr/bin/env bash
# Prepares .env for docker compose: copies .env.example when .env is missing and fills every
# empty secret (database passwords, RS256 key, recruiter login and password hash, agent client
# secret, agent and MCP service keys). Values that are already set are never overwritten.
# Needs: bash, openssl and Docker (the password hash comes from the IdP image, so no local .NET SDK).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
env_file="$root/.env"

random() { openssl rand -hex "$1"; }

if [[ ! -f "$env_file" ]]; then
  (umask 077 && cp "$root/.env.example" "$env_file")
  echo "Created .env from .env.example"
fi
# The file holds secrets, so restrict it on every run.
chmod 600 "$env_file"

tmp=""
trap '[[ -z "$tmp" ]] || rm -f "$tmp"' EXIT

# value_of KEY: current value of KEY in .env (empty when missing or unset)
value_of() {
  local line
  line="$(grep -E "^$1=" "$env_file" | tail -n 1 || true)"
  printf '%s' "${line#*=}"
}

# set_if_empty KEY VALUE: fills KEY only when it has no value yet. VALUE is a function name that
# produces the value, so expensive generators run only when needed.
set_if_empty() {
  local key="$1" generator="$2" value
  if [[ -n "$(value_of "$key")" ]]; then
    echo "Kept existing $key"
    return
  fi
  value="$($generator)"
  tmp="$(umask 077 && mktemp)"
  if grep -qE "^$key=" "$env_file"; then
    while IFS= read -r line || [[ -n "$line" ]]; do
      if [[ "$line" == "$key="* ]]; then printf '%s=%s\n' "$key" "$value"; else printf '%s\n' "$line"; fi
    done < "$env_file" > "$tmp"
  else
    cat "$env_file" > "$tmp"
    printf '%s=%s\n' "$key" "$value" >> "$tmp"
  fi
  cat "$tmp" > "$env_file"
  rm -f "$tmp"
  tmp=""
  echo "Generated $key"
}

# SQL Server demands a complex password: random hex plus the three character classes it checks.
gen_sql_password() { echo "Cj$(random 12)Aa1"; }
gen_signing_key() {
  openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 2>/dev/null \
    | awk 'BEGIN { ORS = "" } { print $0 "\\n" }'
}
gen_login() { echo "recruiter"; }
gen_password() { echo "$(random 8)Aa1"; }
# The hash comes from the IdP image (same code as the IdP), so Docker is the only prerequisite.
# Errors are shown in full. The password is visible in the process list while this runs (demo only).
gen_hash() {
  local out
  out="$(docker build -q -f "$root/ClippyJobsApi/Dockerfile.idp" -t clippyjobs-idp "$root/ClippyJobsApi" 2>&1)" \
    || { printf '%s\n' "$out" >&2; return 1; }
  out="$(docker run --rm clippyjobs-idp hash "$(value_of RECRUITER_PASSWORD)" 2>&1)" \
    || { printf '%s\n' "$out" >&2; return 1; }
  printf '%s' "${out##*$'\n'}"
}
gen_client_id() { echo "clippyjobs-agent"; }
gen_secret() { random 24; }
gen_service_key() { random 32; }

set_if_empty MSSQL_SA_PASSWORD gen_sql_password
set_if_empty API_DB_PASSWORD gen_sql_password
set_if_empty IDP_DB_PASSWORD gen_sql_password
set_if_empty IDP_SIGNING_KEY_PEM gen_signing_key
set_if_empty RECRUITER_LOGIN gen_login
# The plain password and its hash must match. A hash without a known plain password (a hand-made
# .env) is kept, but then nobody can print the password: the user has to clear both to regenerate.
if [[ -z "$(value_of RECRUITER_PASSWORD)" && -z "$(value_of RECRUITER_PASSWORD_HASH)" ]]; then
  set_if_empty RECRUITER_PASSWORD gen_password
elif [[ -z "$(value_of RECRUITER_PASSWORD)" ]]; then
  echo "Kept existing RECRUITER_PASSWORD_HASH, RECRUITER_PASSWORD is empty (plain password unknown)"
else
  echo "Kept existing RECRUITER_PASSWORD"
fi
if [[ -n "$(value_of RECRUITER_PASSWORD)" ]]; then
  set_if_empty RECRUITER_PASSWORD_HASH gen_hash
fi
set_if_empty AGENT_CLIENT_ID gen_client_id
set_if_empty AGENT_CLIENT_SECRET gen_secret
set_if_empty API_IDP_CLIENT_SECRET gen_service_key
set_if_empty MCP_IDP_CLIENT_SECRET gen_service_key
set_if_empty AGENT_SERVICE_API_KEY gen_service_key
set_if_empty MCP_SERVICE_API_KEY gen_service_key

echo
if [[ -n "$(value_of RECRUITER_PASSWORD)" ]]; then
  echo "Recruiter sign-in: $(value_of RECRUITER_LOGIN) / $(value_of RECRUITER_PASSWORD)"
else
  echo "Recruiter sign-in: unknown password. RECRUITER_PASSWORD_HASH is set but RECRUITER_PASSWORD is empty."
  echo "Clear both in .env and run this script again to generate a matching pair."
fi
if [[ -z "$(value_of ANTHROPIC_API_KEY)" ]]; then
  echo "ANTHROPIC_API_KEY is empty: the system starts, but screening runs and the fairness audit are refused."
fi
