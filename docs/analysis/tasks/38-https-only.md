# 38 – HTTPS Only

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/https-only` |
| **Depends on** | 18 |
| **Unlocks** | 37 (do this task first: the return address and the session cookie of the new sign-in depend on the HTTPS address) |
| **arc42** | [7.1](../../arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment), [8.4.6](../../arc42/08-crosscutting-concepts.md#846-browser-security-headers), [11.2](../../arc42/11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications) (D9) |

## Goal
`docker compose up` serves the whole system at `https://localhost:8443` and at no other web address. Nothing is served over plain HTTP to the host any more.

## Decisions (made by the product owner, do not reopen)
- The address is `https://localhost:8443`.
- The system still starts with `docker compose up` and is opened in the browser of the host. No extra command is needed before the start.
- HTTPS only: the host ports 8080, 5001 and 5002 go. The API and the IdP are reached through nginx (`/api/`, `/idp/`), as the app does already.

## Scope
- In: HTTPS in nginx, a local certificate created at the first start, removal of the HTTP ports, the development proxy, tests, documentation, one ADR.
- Out: HTTPS between the containers (that traffic never leaves the Docker networks), a certificate for another host name or address, a public certificate, the database port, `ng serve` itself (a development tool, stays on `http://localhost:4200`), closing the Internet access of `api` and `idp` ([D8](../../arc42/11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications)).

## The certificate
A browser trusts a certificate only if it knows who signed it. Nobody signs certificates for `localhost` publicly, so the system creates its own small certificate authority (CA) and the user imports it once.

- The `app` container creates the CA and a certificate for `localhost`, `127.0.0.1` and `::1` at start-up if there is none, and keeps them in a Docker volume.
- **The private key of the CA is deleted right after signing.** Whoever imports the CA therefore trusts exactly this one certificate; nobody can use the CA to sign another one.
- The user imports `ca.crt` once on the computer where the browser runs. Without the import the browser shows a warning.

## Checked with `nginx:1.29-alpine`

| Question | Result |
|---|---|
| Can the image create the certificate? | Only after `apk add openssl`; the image does not contain it |
| A script in `/docker-entrypoint.d/` creates CA and certificate, then nginx starts | Works. A new container with the same volume keeps the certificate |
| `curl` with the CA, on `localhost` and `127.0.0.1` | Trusted. Without the CA it refuses |
| `http://` on the HTTPS port | nginx detects it (code 497) and can answer with a redirect to `https://` |

Not checked: the import and the CV preview in a real browser.

## Recipe

### Decision record
0. New ADR "HTTPS only with a local certificate" with the next free number, listed in arc42 9. Consequences: (+) passwords and tokens are encrypted up to nginx, and the browser features that need a secure address work; (−) one manual import per computer; (−) a new certificate about every two years, or after the volume was deleted, needs a new import. Rejected: a certificate in the repository (its private key would be public), `mkcert` or `dotnet dev-certs` (must be installed on every host before `docker compose up`).

### App container
1. **Certificate script** in `ClippyJobsApp/`, copied to `/docker-entrypoint.d/`; `openssl` added to the runtime image. It creates the files only when they are missing or expire within 30 days, writes to a temporary place first, and deletes the CA key. Validity: 820 days, the CA 825. The certificate key is readable by root only. The log says "created" or "kept" and, when created, that the CA must be imported again.
2. **nginx** listens on 443 with TLS 1.2 and 1.3, no `listen 80`. `error_page 497` redirects `http://localhost:8443` to `https://`; no page is served over HTTP. **Trap:** build the redirect from `$http_host`, otherwise the port is lost.
3. **Trap: no `Strict-Transport-Security`.** Browsers apply it to the host name without the port, so it would force HTTPS on every other project the user runs on `localhost`. Say this in 8.4.6 and D9; the reason there today ("serves plain HTTP") is then wrong.

### Compose
4. `app`: port `8443:443` and the volume `certs`. Remove the ports of `api` and `idp`. The issuer `http://idp:8080/` and all internal addresses stay. An existing `.env` needs no change.

### Development
5. `proxy.conf.json` forwards `/api` and `/idp` to `https://localhost:8443` with their prefix, because the ports it uses today are gone (`secure: false`, as the proxy does not know the CA). The README of the app says how to point it at a host started with `dotnet run` (API 5069, IdP 5002).

### Docs
6. README:
   - All addresses. The "directly" addresses go.
   - New section "Trust the certificate" after the set-up: `docker compose cp app:/etc/nginx/certs/ca.crt .`, then the import on Windows ("Trusted Root Certification Authorities" of the current user), macOS and Linux, a note for Firefox, how to remove it again, and that `docker compose down -v` deletes the certificate.
   - When Docker runs in a virtual machine: the browser needs `localhost:8443` forwarded to it, like the port of the database in [Database access](../../../README.md#database-access). Copy `ca.crt` to the host.
7. `docs/demo.md`: addresses, and before the `curl` commands `export CURL_CA_BUNDLE=$PWD/ca.crt`. Never `curl -k`.
8. arc42 5.5 (backend URLs), 7.1 (diagram, networks, table), 8.4.6, 8.5.3 (M2), 11.2 (D9), 9; `ClippyJobsApp/README.md`; `docs/analysis/README.md` (baseline, layout, status). At the end search for `localhost:8080`, `5001`, `5002` and `plain HTTP`. Port 8080 inside the containers stays.

## Acceptance Criteria
- [ ] `docker compose up --build` on a fresh clone with a new `.env` is enough to open `https://localhost:8443/careers`.
- [ ] After the import the browser of the host shows no warning, and careers, sign-in, recruiter panel, auditor area and the CV preview work.
- [ ] `http://localhost:8443` only redirects; the ports 8080, 5001 and 5002 of the host are closed.
- [ ] Restarting and rebuilding the containers keeps the certificate.
- [ ] No private key is in the repository or in an image, and the key of the CA exists nowhere after the start.
- [ ] The security headers of 8.4.6 are unchanged on HTTPS responses, and there is no `Strict-Transport-Security`.
- [ ] `ng serve` works against the running stack.
- [ ] The commands of `docs/demo.md` work as written.
- [ ] An existing installation is upgraded with `docker compose up -d --build`, without a change in `.env` and without losing data.

## Tests
- Extend `NginxSecurityHeadersTests`: only TLS is listened on, the redirect for plain HTTP, no `Strict-Transport-Security`, no published HTTP port in `docker-compose.yml`.
- Container of the app: first start creates the files, second start keeps them, an almost expired certificate is replaced, no CA key is left, the certificate is valid for `localhost`.
- Compose stack in a browser that knows the CA: the pages of the second criterion, no console errors.
