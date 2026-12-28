#!/bin/sh
# Creates a local certificate authority (CA) and one certificate per service, each in the volume of
# its service: /certs/<service>/{tls.crt,tls.key,ca.crt}. Does nothing while the existing ones are good.
# The private key of the CA is never stored: whoever trusts the CA trusts exactly these certificates.
set -eu
umask 077

certs=/certs
services="app api idp agent mcp"
days="${CERTIFICATE_DAYS:-820}"
renew_before_seconds=$((30 * 24 * 3600))

# The user that the service runs as, the only one who may read its key
owner_of() {
  case "$1" in
    app) echo 0 ;;
    agent) echo 10001 ;;
    *) echo 1654 ;;
  esac
}

names_of() {
  case "$1" in
    app) echo "DNS:localhost,IP:127.0.0.1,IP:::1" ;;
    api | idp) echo "DNS:$1,DNS:localhost,IP:127.0.0.1,IP:::1" ;;
    *) echo "DNS:$1,DNS:localhost" ;;
  esac
}

# All from the same CA, key and certificate belong together, and no certificate expires soon
is_good() {
  dir="$certs/$1"
  [ -s "$dir/tls.crt" ] && [ -s "$dir/tls.key" ] && [ -s "$dir/ca.crt" ] || return 1
  cmp -s "$dir/ca.crt" "$certs/app/ca.crt" || return 1
  openssl verify -CAfile "$dir/ca.crt" "$dir/tls.crt" >/dev/null 2>&1 || return 1
  openssl x509 -checkend "$renew_before_seconds" -noout -in "$dir/tls.crt" >/dev/null || return 1
  [ "$(openssl x509 -pubkey -noout -in "$dir/tls.crt")" = "$(openssl pkey -pubout -in "$dir/tls.key")" ]
}

all_good=true
for service in $services; do
  is_good "$service" || all_good=false
done
if [ "$all_good" = true ]; then
  echo "Certificates kept"
  exit 0
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

openssl req -x509 -newkey rsa:2048 -nodes -days "$((days + 5))" \
  -subj "/O=ClippyJobs/CN=ClippyJobs local CA $(date -u +%Y-%m-%d)" \
  -addext "basicConstraints=critical,CA:TRUE,pathlen:0" -addext "keyUsage=critical,keyCertSign" \
  -keyout "$work/ca.key" -out "$work/ca.crt" 2>/dev/null

for service in $services; do
  openssl req -newkey rsa:2048 -nodes -subj "/O=ClippyJobs/CN=$service" \
    -keyout "$work/$service.key" -out "$work/$service.csr" 2>/dev/null
  cat > "$work/$service.ext" <<EOF
basicConstraints=CA:FALSE
keyUsage=critical,digitalSignature
extendedKeyUsage=serverAuth
subjectAltName=$(names_of "$service")
EOF
  openssl x509 -req -in "$work/$service.csr" -CA "$work/ca.crt" -CAkey "$work/ca.key" -CAcreateserial \
    -days "$days" -extfile "$work/$service.ext" -out "$work/$service.crt" 2>/dev/null
done
rm "$work/ca.key"

for service in $services; do
  dir="$certs/$service"
  mkdir -p "$dir"
  install -m 400 -o "$(owner_of "$service")" "$work/$service.key" "$dir/tls.key"
  install -m 444 "$work/$service.crt" "$dir/tls.crt"
  install -m 444 "$work/ca.crt" "$dir/ca.crt"
done

echo "Certificates created. Import the new ca.crt into your browser or system (README, \"Trust the certificate\")."
echo "Services that were already running use them after: docker compose restart"
