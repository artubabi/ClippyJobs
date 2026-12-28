# 11. Risks and Technical Debt

[← Back to contents](README.md)

## 11.1 Risks

| ID | Risk | Probability / impact | Mitigation |
|----|------|----------------------|------------|
| R1 | **New prompt injection techniques** bypass the sanitiser | High / medium | Defence in depth ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)). Attack corpus extended together with the tests. |
| R2 | **Model non-determinism** distorts the fairness test (differences caused by noise, not by the attribute) | High / high | N repetitions, aggregation, A/A control, practical effect threshold, "insufficient power" report ([8.8](08-crosscutting-concepts.md#88-fairness-audit-concept)) |
| R3 | **Sanitiser false positives** (CVs about AI or security) | Medium / low | A flag does not block the assessment, it only routes it to review. The original CV is available to the recruiter. |
| R4 | **Model costs** of the audit (pairs × 2 × N) | Medium / medium | Audit budget, run limits, configurable model |
| R5 | **Narrow attribute dictionaries** create a false sense of no bias | Medium / high | The report describes the test scope (attributes, values, number of pairs). Dictionaries are versioned in `ClippyJobs.SyntheticData`. |
| R6 | **EF model and DbUp schema drift apart** | Medium / medium | Integration test after migrations in CI |
| R7 | **Claude Agent SDK API changes** (fast-moving library) | Medium / medium | Pinned version, isolation in one service, tests of tool configuration and limits |
| R8 | **Anthropic API unavailable** | Low / medium | Retry with backoff, `Failed` status with retry option. The rest of the system (pipeline, portal) keeps working. |
| R9 | **Agent hallucinations** (competences not present in the CV) | Medium / high | Verbatim CV quotes required, validation in the API, recruiter decision |
| R10 | **Secrets leaking** into the repository | Low / high | `.env` in `.gitignore`, `.env.example` without values, secret scanning in CI |
| R11 | **Malicious or unusual PDF** in the seed or audit data (parser exploit, hidden content missed by the extractor) | Low / medium | CVs come only from the synthetic data library. Limits and rejection of active content, flagging, PDF library updates. |
| R12 | **Spam applications** through the anonymous portal (rate limit bypassed with many IPs) | Medium / low | Token bucket per IP, one active application per CV and posting ([ADR-015](adr/ADR-015-one-active-application-per-cv-and-posting.md)), no automatic screening, recruiter review |
| R13 | **Full CV processed by the agent** (personal data reaches the model) | Low / medium | Isolated environment assumption ([2.3](02-architecture-constraints.md#23-assumptions)), synthetic data only. Real data would require PII redaction before the agent. |
| R14 | **Package licence changes** (a free package becomes commercial) | Medium / medium | Free-licence constraint ([2.1](02-architecture-constraints.md#21-technical-constraints)), pinned versions, licence check on upgrades |
| R15 | **The assistant gives wrong or overreaching advice** (a misread assessment, a hint whom to reject, an answer from memory) | Medium / medium | Read-only tools and a token that can only read, refusal rules, sources the recruiter can check, the notice that it only advises, decisions behind the `Recruiter` policy and the domain rules ([8.4.8](08-crosscutting-concepts.md#848-ai-assistant)). Real-model behaviour is only checked by hand ([M4](08-crosscutting-concepts.md#853-verification)). |

## 11.2 Technical Debt (deliberate simplifications)

| ID | Simplification | Consequence |
|----|----------------|-------------|
| D1 | Fixed demo users whose password is the login ([ADR-020](adr/ADR-020-demo-users-in-microsoft-identity.md)), no MFA, lockout, user management or refresh tokens in the IdP | Not production-ready. OpenIddict and Microsoft Identity allow adding these features later without changing the API policies. |
| D2 | No CV upload, candidate accounts, contact data or status tracking | Candidates apply only with predefined CVs. The process is a demonstration, not a real careers site. |
| D3 | Polling of run status instead of push (SignalR/SSE) | Higher latency and traffic, acceptable for a single user |
| D4 | Rule-based sanitiser | Limited effectiveness against new attacks (R1) |
| D5 | Fairness audit only on template-based synthetic CVs | Results do not transfer directly to real CVs |
| D6 | No CAPTCHA in the portal | Spam applications are possible (R12) |
| D7 | No interview scheduling | Interviews are organised outside the system. The recruiter only records the `Interviewed` stage. |
| D8 | Compose networks separate only the agent and the MCP server: `app`, `api` and `idp` have Internet access through `default` | A compromised front-end container could call out. Acceptable for the local demo ([7.1](07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment)). |
| D9 | The Content Security Policy allows inline styles (`style-src 'unsafe-inline'`) and nginx sends no `Strict-Transport-Security`, because it would apply to every project on `localhost` | Style injection is possible if markup is ever injected, scripts stay blocked. Acceptable for the local demo ([8.4.6](08-crosscutting-concepts.md#846-browser-security-headers)). |
| D10 | The assistant returns its complete answer in one response (no streaming) and keeps no conversation on the server ([ADR-018](adr/ADR-018-ai-assistant-read-only-advisor.md)) | The recruiter waits up to the time limit of a question with only a typing indicator, and a conversation is lost with the browser tab |
| D11 | Access tokens cannot be revoked: the IdP stores only authorization codes and no access tokens, so a token ends only with its lifetime (users at most 60 min). Signing out ends the session at the IdP, but tokens in other tabs stay valid. A leaked token is usable until then. On the assistant path (agent, CLI, MCP server) the tokens are audience-bound, read-only and short-lived ([ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md)), which limits the damage but does not revoke; the recruiter's full token reaches only the SPA, the API and the IdP. |
| D12 | An alarm of a fairness audit is shown only to the auditor, and nothing notifies the recruiter ([ADR-021](adr/ADR-021-separate-auditor-role.md)) | The auditor must pass the result on outside the system |
