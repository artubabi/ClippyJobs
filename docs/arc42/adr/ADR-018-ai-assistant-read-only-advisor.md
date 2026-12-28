# ADR-018: The AI Assistant Is a Read-only Advisor in the Agent Service

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. See also [ADR-019](ADR-019-mcp-validated-audience-bound-tokens.md), which replaced forwarding the recruiter's token by token exchange, and [ADR-021](ADR-021-separate-auditor-role.md), which removed the fairness audits from the data that is exposed here.

## Context
Recruiters ask how the system works (stages, "needs human review", error codes, the budget) and what the live data says (what waits for screening, why the agent gave a CV its score, what the last fairness audit found). The read-only MCP server of [ADR-017](ADR-017-read-only-mcp-server.md) already offers this data and the documentation as tools. Recruitment decisions belong to the recruiter ([ADR-007](ADR-007-human-decides-rejection.md), [8.4.3](../08-crosscutting-concepts.md#843-human-approval)). Assessments and quotes derive from untrusted CVs ([8.4.1](../08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)), and every model call costs money.

## Decision
- **The assistant only advises.** It explains and links, and it refuses to decide or recommend whom to reject or hire, to infer or rank by protected attributes, to reproduce CV content, to reveal secrets and to leave the scope of ClippyJobs. Its only tools are the read-only tools of the MCP server, pinned by name, so it cannot change anything ([5.3](../05-building-block-view.md#assistant-mode), [8.4.8](../08-crosscutting-concepts.md#848-ai-assistant)).
- **A second mode of the agent service** (`POST /assistant`), with the same SDK hardening as a screening run (no built-in tools, `dontAsk`, no setting sources, no session transcripts). Rejected: a second AI service, which would duplicate the model key, the egress network, the CLI hardening and their tests.
- **The recruiter's token is forwarded** from the API through the agent to the MCP server, which forwards it to the API *(replaced by [ADR-019](ADR-019-mcp-validated-audience-bound-tokens.md): each hop gets an exchanged token of the recruiter)*, so the assistant reads exactly what the recruiter may read and the logs show the recruiter ([8.3](../08-crosscutting-concepts.md#83-authentication-and-authorisation)). Rejected: a service account, which would need a new role and could read more than the person asking.
- **No conversation is stored.** The history lives in the browser tab and is sent with each question; the API and the agent keep and log only metadata. Rejected: a conversation table, which would need a retention period, an access rule and an audit decision for text that may quote CVs.
- **The complete answer is returned** in one response, with a typing indicator in the app. Rejected for now: streaming through the API and nginx, which would need server-sent events end to end and output checks on partial text.

## Consequences
- (+) No write path exists: even a manipulated model can only read what the recruiter may read, and the output checks remove invalid links and withhold leaked secrets.
- (+) One hardened place for model calls, one model key and one egress route.
- (+) Nothing to retain, export or delete about conversations.
- (−) Every question costs money; it is bounded per question, per recruiter and per hour ([8.4.4](../08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) and is not counted in the screening or audit budgets.
- (−) A long question blocks one agent request for up to its time limit, and the recruiter sees nothing until the answer is complete.
- (−) Whether a real model follows the refusal rules is shown only by a manual check ([M4](../08-crosscutting-concepts.md#853-verification)), not in CI.
