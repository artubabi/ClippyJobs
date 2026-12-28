# ADR-017: A Separate, Read-only MCP Server in .NET with the Recruiter's Token

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. See also [ADR-019](ADR-019-mcp-validated-audience-bound-tokens.md), which replaced forwarding the recruiter's token by token exchange, and [ADR-021](ADR-021-separate-auditor-role.md), which removed the fairness audits from the data that is exposed here.

## Context
An AI assistant for the recruiter (task 30), and later other MCP clients, should explain the system and the live data of the recruiter panel: postings, the pipeline, assessments, screening runs, the budget, fairness audits and the documentation. The agent already has an MCP server, but it runs in-process, belongs to one screening run and writes assessments ([ADR-002](ADR-002-agent-python-claude-agent-sdk.md), [ADR-003](ADR-003-api-agent-communication-and-tool-permissions.md)). The assistant only advises: the recruiter decides ([8.4.3](../08-crosscutting-concepts.md#843-human-approval)). Assessments and quotes derive from untrusted CVs ([8.4.1](../08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)).

## Decision
- **A separate container `clippyjobs-mcp`** on the internal `backend` network serves the tools over MCP Streamable HTTP, stateless ([5.7](../05-building-block-view.md#57-level-2--clippyjobs-mcp)). Rejected: a second in-process server in the agent, which nothing else could reuse.
- **.NET on the official C# MCP SDK** (`ModelContextProtocol.AspNetCore`, Apache-2.0). Rejected: Python like the agent. The server only calls the API, so Python adds nothing the agent needs from it, it would double the stack for this service and it could not reuse `ClippyJobs.Common` (Serilog, correlation id, error handling, token bucket). Clients talk to it over HTTP, so its language does not matter to them.
- **The recruiter's token is forwarded** on every API call, next to a shared service key for the MCP clients. *(Replaced by [ADR-019](ADR-019-mcp-validated-audience-bound-tokens.md): the recruiter's identity still reaches the API, in an exchanged token.)* The API validates the token on every call, so a client sees exactly what the recruiter sees in the panel ([8.3](../08-crosscutting-concepts.md#83-authentication-and-authorisation)). Rejected: a read-only service account, which needs a new IdP role and makes the audit trail and the logs show the service instead of the person.
- **The documentation is bundled into the image and searched as plain text** (case-insensitive terms over the sections of the Markdown files). Rejected: an embeddings index, a vector store and model calls for a few dozen files.
- **Read-only by construction:** the API client has only a `GET` method, a handler refuses every other HTTP method, every tool is a read, and no tool returns CV text or the PDF. Where a tool needs data that no endpoint offers, a read-only endpoint is added to the API (`GET /screening-runs`).

## Consequences
- (+) Any MCP client can reuse the tools, and what it can read is decided by the API's existing policies, with the person in the logs and the audit trail.
- (+) No write path exists, so even a fully manipulated client cannot change anything through the server.
- (+) One technology stack for the hosts that only call the API, sharing `ClippyJobs.Common`.
- (−) One more container, key and set of limits to configure ([7.2](../07-deployment-view.md#72-configuration-and-secrets)).
- (−) The bundled documentation is as old as the image: a documentation change needs a rebuild of `mcp`.
- (−) A plain term search finds words, not meaning; a question in other words than the documentation's may find nothing.
