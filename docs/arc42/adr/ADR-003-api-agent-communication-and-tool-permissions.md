# ADR-003: API ↔ Agent Communication and Tool Permissions

**Status:** Accepted

## Context
The agent needs to read posting data and CVs and to record assessments, but it must not access the database or make recruitment decisions. An agent run takes from tens of seconds to several minutes.

## Decision
- The recruiter commissions a run for a posting and a chosen number of CVs. The API creates a `ScreeningRun` with the selected applications and sends it asynchronously to the agent (`POST /runs`, authenticated with a shared service key on the internal network). The UI polls the run status.
- Agent tools call narrow `/api/agent/runs/{runId}/...` endpoints protected by the `Agent` policy. The agent obtains its `Agent` role token from the IdP (`client_credentials`).
- Tool set: `get_job_requirements`, `list_candidates`, `get_candidate_cv` (read) and `submit_assessment`, `propose_shortlist` (propose). Built-in SDK tools are disabled.
- On every call the API checks that the run is active and that the resource belongs to the run.
- Run completion is reported by the service code (`/completion`), not by the model.

## Consequences
- (+) The agent has no database access, and all rules and validation are enforced in one place (API/Core).
- (+) Least privilege is verifiable: the tool list and the policies are configuration covered by automated tests.
- (−) More HTTP traffic and additional endpoints to maintain.
- (−) Asynchronous processing requires handling timeouts and intermediate states (Scheduling).
