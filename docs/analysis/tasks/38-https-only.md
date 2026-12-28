# 38 – HTTPS Only

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/https-only` |
| **Depends on** | 33, 34 |
| **Unlocks** | 37 (do this task first: the return address and the session cookie of the new sign-in depend on the HTTPS address) |
| **arc42** | [7.1](../../arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment), [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [8.4.6](../../arc42/08-crosscutting-concepts.md#846-browser-security-headers), [11.2](../../arc42/11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications) (D9) |

## Goal
`docker compose up` serves everything over HTTPS: to the browser and between the containers. No container listens on plain HTTP any more.

## Decisions (made by the product owner, do not reopen)
- Addresses on the host: app `https://localhost:8443`, API `https://localhost:5001`, IdP `https://localhost:5002`. Port 8080 goes.
- The containers talk to each other over HTTPS too.
- The system still starts with `docker compose up` and is opened in the browser of the host. No extra command is needed before the start.
- `ng serve` stays on `http://localhost:4200`.

## Scope
- In: a local certificate authority and certificates created at the first start, HTTPS in all five services, checking of the certificates by every caller, the development proxy, tests, documentation, one ADR.
- Out: SQL Server (not HTTP; its connections are encrypted already, `TrustServerCertificate=True` stays), client certificates between the services, a certificate for another host name or address, a public certificate, the networks and who may reach whom.

## The certificates
A program trusts a certificate only if it knows who signed it. Nobody signs certificates for `localhost` or `idp` publicly, so the system creates its own small certificate authority (CA).

- A one-off job `certs` runs before all other services. If there are no certificates, it creates the CA and one certificate per service:

  | Certificate | Valid for |
  |---|---|
  | `app` | `localhost`, `127.0.0.1`, `::1` |
  | `api`, `idp` | the service name and `localhost`, `127.0.0.1`, `::1` |
  | `agent`, `mcp` | the service name and `localhost` |

- **The private key of the CA is deleted right after signing.** Whoever imports the CA therefore trusts exactly these certificates; nobody can use it to sign another one.
- Every service gets a volume of its own with its key, its certificate and the public `ca.crt`. No service can read the key of another one.
- The user imports `ca.crt` once on the computer where the browser runs. Without it the browser shows a warning for each of the three addresses.

## Who calls whom
Every caller checks the certificate. Turning the check off anywhere is not a solution.

| Caller | Calls | How it learns to trust the CA |
|---|---|---|
| nginx (`app`) | `api`, `idp` | `proxy_ssl_trusted_certificate` with `proxy_ssl_verify on` |
| `api` | `idp` (keys, token exchange), `agent` | environment variable `SSL_CERT_FILE` |
| `mcp` | `idp`, `api`, itself (health check) | environment variable `SSL_CERT_FILE` |
| `agent`, Python code | `idp`, `api` | an SSL context with the CA file for the `httpx` client |
| `agent`, Claude CLI | `mcp` and the Anthropic API | `NODE_EXTRA_CA_CERTS` in the `env` of the assistant options |

## Checked with the images of today
Tried in throwaway containers on a network without Internet:

| Question | Result |
|---|---|
| Certificate for `localhost`: `curl` with the CA, and a new container with the same volume | Trusted; the certificate is kept |
| `http://` on the HTTPS port of nginx | nginx detects it (code 497) and can redirect to `https://` |
| nginx → .NET with `proxy_ssl_verify on` | Works; with a wrong CA `502` |
| **nginx without `proxy_ssl_verify`** | **Accepts any certificate. This is the default** |
| .NET host on HTTPS with PEM files, configured only by environment variables | Works |
| .NET → IdP | With `SSL_CERT_FILE` works, without it no request reaches the IdP |
| Agent service with `uvicorn --ssl-certfile --ssl-keyfile` | Works |
| `httpx` | With an SSL context works, without it refuses |
| Claude CLI → MCP address | With `NODE_EXTRA_CA_CERTS` works, without it "unable to verify the first certificate" |

Not checked: the import in a real browser, and a complete assistant answer or screening run (they need the model key).

## Recipe

### Decision record
0. New ADR "HTTPS only with a local certificate authority" with the next free number, listed in arc42 9. Consequences: (+) passwords, tokens and CV data are encrypted on every hop, and the browser features that need a secure address work; (−) one manual import per computer; (−) new certificates about every two years, or after the volumes were deleted, need a new import; (−) every caller needs a setting for the CA. Rejected: certificates in the repository (their keys would be public), `mkcert` or `dotnet dev-certs` (must be installed on every host before `docker compose up`), one shared certificate for all services (every container could then pose as every other one).

### Certificates
1. **Job `certs`**: a small image (Alpine with `openssl`) with a script, in its own folder. It creates everything new when a file is missing or expires within 30 days, otherwise nothing. It writes to a temporary place first and deletes the CA key. RSA 2048, certificates 820 days, CA 825 days. The log says "created" or "kept" and, when created, that `ca.crt` must be imported again.
   - **Trap:** the services do not run as root. Each key belongs to the user of its service and only that user can read it: .NET 1654, agent 10001, nginx root.
   - All services depend on it with `service_completed_successfully`. Running containers read new certificates only after `docker compose restart`.

### Services
2. **nginx** listens on 443 with TLS 1.2 and 1.3, no `listen 80`. `error_page 497` redirects to `https://`, built from `$http_host`, otherwise the port is lost. The upstreams become `https://api:8443` and `https://idp:8443`, in all three proxy locations with the trusted CA, `proxy_ssl_verify on` and `proxy_ssl_server_name on`.
   - **Trap: no `Strict-Transport-Security`.** Browsers apply it to the host name without the port, so it would force HTTPS on every other project the user runs on `localhost`. Say this in 8.4.6 and D9; the reason there today ("serves plain HTTP") is then wrong.
3. **.NET hosts** (`api`, `idp`, `mcp`), by environment: `ASPNETCORE_HTTPS_PORTS=8443`, an empty `ASPNETCORE_HTTP_PORTS` (the base image sets 8080), `Kestrel__Certificates__Default__Path` and `__KeyPath`, `SSL_CERT_FILE` for `api` and `mcp`. In the code:
   - the default addresses `http://idp:8080` and `http://api:8080` in the two `DependencyInjection.cs` and in `ApiClientSettings`;
   - `HealthProbe` of the MCP server asks `https://localhost:<HTTPS port>`;
   - `DisableTransportSecurityRequirement()` in `OpenIddictSetup` goes, so the IdP itself refuses plain HTTP. The integration tests of the IdP then need `https://` base addresses.
4. **Agent**: `uvicorn` with the certificate, port 8443, a setting for the path of the CA file, used for `httpx` and passed to the CLI in the **assistant** options only; screening runs do not call the MCP server over the network. Default addresses in `settings.py`.
   - **Trap:** never set `SSL_CERT_FILE` for this container. It would replace the public authorities, and the agent also calls the Anthropic API.
5. **Compose**: host ports `8443:443`, `5001:8443`, `5002:8443`; all addresses between the services with `https://…:8443`; the issuer becomes `https://idp:8443/`; `Jwt__RequireHttpsMetadata` and `Mcp__RequireHttpsMetadata` go, because `true` is the default. The networks stay. An existing `.env` needs no change.
   - The changed issuer makes tokens from before the upgrade invalid: whoever is signed in signs in again.

### Development
6. `proxy.conf.json`: `https://localhost:5001` and `https://localhost:5002`, prefixes as today, `secure: false`, because the proxy does not know the CA.

### Docs
7. README:
   - All addresses, with the direct ones of the API and the IdP.
   - New section "Trust the certificate" after the set-up: how to copy `ca.crt` out of the `app` container with `docker compose cp`, then the import on Windows ("Trusted Root Certification Authorities" of the current user), macOS and Linux, a note for Firefox, how to remove it again, and that `docker compose down -v` deletes the certificates.
   - When Docker runs in a virtual machine: the ports 8443, 5001 and 5002 must be forwarded to `localhost` of the host, like the port of the database in [Database access](../../../README.md#database-access).
8. `docs/demo.md`: addresses, and `export CURL_CA_BUNDLE=$PWD/ca.crt` before the `curl` commands. Never `curl -k`.
9. arc42 3.2, 5.3, 5.5, 5.7 (addresses), 7.1 (diagram, table, new job), 7.2 (variables), 7.3 (start-up order), 8.3 ("plain HTTP" of the IdP), 8.4.6, 8.5 (threat: listening between containers), 8.5.3 (M2), 11.2 (D9), 9; `ClippyJobsApp/README.md`; `docs/analysis/README.md` (baseline, layout, status) and `docs/analysis/contracts/agent-tools.md`. At the end search for `http://`, `:8080` and `RequireHttps`; earlier task files keep their history.

## Acceptance Criteria
- [ ] `docker compose up --build` on a fresh clone with a new `.env` is enough to open `https://localhost:8443/careers`, `https://localhost:5001/health` and the discovery document on `https://localhost:5002`. *Checked in parts: the certificates from empty volumes and the start of the existing installation; not a complete start with an empty database.*
- [ ] After the import the browser of the host shows no warning on the three addresses, and careers, sign-in, recruiter panel, auditor area and the CV preview work. *Checked with Chromium on Linux with an imported CA; not with a browser on Windows.*
- [x] No container accepts an unencrypted web request. The only answer to one is the redirect of nginx on port 8443. Port 8080 of the host is closed.
- [x] Every caller in the table above refuses a server whose certificate is not signed by the CA.
- [x] A service can read only its own key. No private key is in the repository or in an image, and the key of the CA exists nowhere after the start.
- [x] Restarting and rebuilding the containers keeps the certificates.
- [x] The dashboard shows the state of the agent as before, and the health check of `mcp` is healthy.
- [x] The security headers of 8.4.6 are unchanged, and there is no `Strict-Transport-Security`.
- [x] `ng serve` works against the running stack, and the commands of `docs/demo.md` work as written.
- [x] An existing installation is upgraded with `docker compose up -d --build`, without a change in `.env` and without losing data.

## Tests
- `NginxSecurityHeadersTests`: only TLS is listened on, every proxy location checks the certificate, the redirect for plain HTTP, no `Strict-Transport-Security`.
- A test on `docker-compose.yml`: no `http://` address and no port 8080.
- Job `certs`: the first run creates the files, the second keeps them, an almost expired certificate is replaced, names and owners are right, no CA key is left.
- .NET: the IdP refuses plain HTTP; the health probe uses HTTPS. Agent: the CA reaches `httpx` and the assistant options, not the screening options; without the setting the public authorities apply.
- Compose stack: both sign-ins, a posting, the agent status, a token exchange through the MCP server, a call with a wrong CA for each caller, and the pages in a browser that knows the CA.
- With the model key and only after the product owner agreed, because it costs money: one assistant question and one screening run.
