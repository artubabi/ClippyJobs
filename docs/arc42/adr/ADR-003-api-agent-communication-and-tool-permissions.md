# ADR-003: API ↔ Agent Communication and Tool Permissions

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
The agent needs to read posting data and CVs and to record assessments, but it must not access the database or make recruitment decisions. An agent run takes from tens of seconds to several minutes.

## Decision
- The recruiter commissions a run for a posting and a chosen number of CVs. The API creates a `ScreeningRun` with the selected applications and sends it asynchronously to the agent (`POST /runs`, authenticated with a shared service key on the internal network). The UI polls the run status ([6.3](../06-runtime-view.md#63-screening-and-shortlist-proposal-main-scenario)).
- Agent tools call narrow, run-scoped `/api/agent/runs/{runId}/...` endpoints protected by the `Agent` policy. The agent obtains its token from the IdP with `client_credentials`.
- The tool set is read-only or proposal-only and is defined in [5.3](../05-building-block-view.md#agent-tools-and-permissions). Built-in SDK tools are disabled.
- On every call the API checks that the run is active and that the resource belongs to the run.
- Run completion is reported by the service code, not by the model. Stale runs are timed out by a background service in the API.

## Consequences
- (+) The agent has no database access, and all rules and validation are enforced in one place (API/Core).
- (+) Least privilege is verifiable: the tool list and the policies are configuration covered by automated tests.
- (−) More HTTP traffic and additional endpoints to maintain.
- (−) Asynchronous processing requires handling timeouts and intermediate states.
