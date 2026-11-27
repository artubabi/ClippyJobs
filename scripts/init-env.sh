#!/usr/bin/env bash
# Prepares .env for docker compose: copies .env.example when .env is missing and fills every
# empty secret (database passwords, RS256 key, recruiter login and password hash, agent client
# secret and service key). Values that are already set are never overwritten.
# Needs: bash, openssl, the .NET SDK from global.json (for the password hash, IdP helper).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
env_file="$root/.env"

random() { openssl rand -hex "$1"; }

if [[ ! -f "$env_file" ]]; then
  cp "$root/.env.example" "$env_file"
  chmod 600 "$env_file"
  echo "Created .env from .env.example"
fi

# value_of KEY: current value of KEY in .env (empty when missing or unset)
value_of() {
  local line
  line="$(grep -E "^$1=" "$env_file" | tail -n 1 || true)"
  printf '%s' "${line#*=}"
}

# set_if_empty KEY VALUE: fills KEY only when it has no value yet. VALUE is a function name that
# produces the value, so expensive generators run only when needed.
set_if_empty() {
  local key="$1" generator="$2" value tmp
  if [[ -n "$(value_of "$key")" ]]; then
    echo "Kept existing $key"
    return
  fi
  value="$($generator)"
  tmp="$(mktemp)"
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
gen_hash() {
  (cd "$root" && dotnet run \
    --project ClippyJobsApi/src/ClippyJobs.IdentityProvider.Api -- hash "$(value_of RECRUITER_PASSWORD)") | tail -n 1
}
gen_client_id() { echo "clippyjobs-agent"; }
gen_secret() { random 24; }
gen_service_key() { random 32; }

set_if_empty MSSQL_SA_PASSWORD gen_sql_password
set_if_empty IDP_DB_PASSWORD gen_sql_password
set_if_empty IDP_SIGNING_KEY_PEM gen_signing_key
set_if_empty RECRUITER_LOGIN gen_login
set_if_empty RECRUITER_PASSWORD gen_password
set_if_empty RECRUITER_PASSWORD_HASH gen_hash
set_if_empty AGENT_CLIENT_ID gen_client_id
set_if_empty AGENT_CLIENT_SECRET gen_secret
set_if_empty AGENT_SERVICE_API_KEY gen_service_key

echo
echo "Recruiter sign-in: $(value_of RECRUITER_LOGIN) / $(value_of RECRUITER_PASSWORD)"
if [[ -z "$(value_of ANTHROPIC_API_KEY)" ]]; then
  echo "ANTHROPIC_API_KEY is empty: the system starts, but screening runs and the fairness audit are refused."
fi
