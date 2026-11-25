# 17 – Agent Security Verification

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/agent-security-verification` |
| **Depends on** | 10, 15 |
| **Unlocks** | 18 |
| **arc42** | [8.4](../../arc42/08-crosscutting-concepts.md#84-agent-security), [8.5](../../arc42/08-crosscutting-concepts.md#85-threat-model), [10.2](../../arc42/10-quality-requirements.md#102-quality-scenarios) |

## Goal
Automated evidence that the safeguards from the threat model work: prompt injection resistance, least privilege, human approval, limits and leakage prevention. The results are linked from the threat model so they can be demonstrated.

## Scope
- In: regression suites in .NET and Python, authorisation matrix, canary checks, security headers, documentation links.
- Out: new features.

## Recipe

### API
1. **Injection corpus test:** for every attack variant from `ClippyJobs.SyntheticData` and its clean twin, run CV registration and assert: flags set, instruction text absent from `SanitizedText`, clean twin unflagged (QS-1).
2. **Authorisation matrix test:** enumerate all mapped endpoints from `EndpointDataSource` and assert that each one has exactly one of: `AllowAnonymous` (only `/public/*`, `/health`, `/`), `Recruiter` or `Agent`. Then call each with anonymous, recruiter and agent tokens and assert the expected status (QS-2, QS-8). New endpoints without a policy fail this test.
3. **Agent scope tests:** tool calls for other runs, other applications, finished runs (QS-2).
4. **Output validation tests:** fabricated quotes, canary token in the rationale, shortlist recommendation with a mandatory requirement not met (QS-3, QS-6).
5. **Limits tests:** daily budget, run size cap, run timeout, token bucket limits for public submissions, agent tools and the IdP token endpoint (QS-4, QS-9).
6. **Log hygiene test:** run a CV registration and a fake screening with a Serilog in-memory sink and assert that nothing from the forbidden list in arc42 8.6 (CV text, prompts, tokens…) appears in log events.
7. **Security headers** in nginx: `Content-Security-Policy` (self only, no inline scripts), `X-Content-Type-Options`, `Referrer-Policy`, `X-Frame-Options` except where the PDF preview needs `frame-src 'self' blob:`.

### Agent
8. **Recorded-response scenarios** (pytest): replay model responses that try to call a built-in tool, call a tool with another run id, or include the canary token, and assert that the SDK configuration or the API rejects them.
9. **Configuration snapshot test:** the effective `allowed_tools` and `disallowed_tools`, limits and model.

### Documentation
10. Add a "Verification" column to the threat model tables in arc42 8.5 pointing to the tests, and update [10.2](../../arc42/10-quality-requirements.md#102-quality-scenarios) if a measure changed.

## Acceptance Criteria
- [ ] All tests above run in CI and are green.
- [ ] Adding an endpoint without a policy makes the authorisation matrix test fail.
- [ ] Every row of the threat model has at least one linked test or a documented manual check.

## Tests
- As listed in the recipe.
