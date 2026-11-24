# 11. Risks and Technical Debt

## 11.1 Risks

| ID | Risk | Probability / impact | Mitigation |
|----|------|----------------------|------------|
| R1 | **New prompt injection techniques** bypass the sanitiser | High / medium | Defence in depth (ADR-006): data isolation, limited tools, output validation, human decision. Attack corpus extended together with the tests. |
| R2 | **Model non-determinism** distorts the fairness test (differences caused by noise, not by the attribute) | High / high | N repetitions, aggregation, A/A control, practical effect threshold, "insufficient power" report |
| R3 | **Sanitiser false positives** (CVs about AI or security) | Medium / low | A flag does not block the assessment, it only routes it to review. The original CV is available to the recruiter. |
| R4 | **Model costs** of the audit (pairs × 2 × N) | Medium / medium | Audit budget, run limits, configurable model |
| R5 | **Narrow attribute dictionaries** create a false sense of no bias | Medium / high | The report describes the test scope (attributes, values, number of pairs). Dictionaries are versioned in `ClippyJobs.SyntheticData`. |
| R6 | **EF model and DbUp schema drift apart** | Medium / medium | Integration test after migrations in CI |
| R7 | **Claude Agent SDK API changes** (fast-moving library) | Medium / medium | Pinned version, isolation in one service, tests of tool configuration and limits |
| R8 | **Anthropic API unavailable** | Low / medium | Retry with backoff, `Failed` status with retry option. The rest of the system (pipeline, interviews, portal) keeps working. |
| R9 | **Agent hallucinations** (competences not present in the CV) | Medium / high | Verbatim CV quotes required, validation in the API, recruiter decision |
| R10 | **Secrets leaking** into the repository | Low / high | `.env` in `.gitignore`, `.env.example` without values, secret scanning in CI |
| R11 | **Malicious or unusual PDF** (parser exploit, hidden content missed by the extractor, scans without a text layer) | Medium / medium | Limits and rejection of active content, flagging, PDFs without text rejected with a message (no OCR), PDF library updates |
| R12 | **Spam and fake applications** through the anonymous portal (rate limit bypassed with many IPs) | Medium / low | Rate limit, file limits, no automatic screening, recruiter review |
| R13 | **Full CV processed by the agent** (personal data reaches the model) | Low / medium | Isolated environment assumption (2.3), synthetic data only, network isolation of the agent. Real data would require PII redaction before the agent. |

## 11.2 Technical Debt (deliberate simplifications)

| ID | Simplification | Consequence |
|----|----------------|-------------|
| D1 | Custom IdP with a single recruiter account, no MFA or refresh tokens | Not production-ready. It can be replaced with a standard OIDC provider without changing the API policies. |
| D2 | No candidate accounts, status tracking or e-mail notifications | The candidate only receives an application number. The recruiter makes contact outside the system, and reminders are shown only in the app. |
| D3 | Polling of run status instead of push (SignalR/SSE) | Higher latency and traffic, acceptable for a single user |
| D4 | Rule-based sanitiser | Limited effectiveness against new attacks (R1) |
| D5 | Fairness audit only on template-based synthetic CVs | Results do not transfer directly to real CVs |
| D6 | No e-mail verification or CAPTCHA in the portal | Fake applications are possible (R12) |
