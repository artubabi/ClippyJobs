# 30 – AI Assistant for the Recruiter

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/ai-assistant` |
| **Depends on** | 29 |
| **Unlocks** | – |
| **arc42** | [1](../../arc42/01-introduction-and-goals.md), [3](../../arc42/03-context-and-scope.md), [5.3](../../arc42/05-building-block-view.md#agent-service-implementation), [5.5](../../arc42/05-building-block-view.md#55-level-2--clippyjobsapp), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [8.4](../../arc42/08-crosscutting-concepts.md#84-agent-security), [8.4.3](../../arc42/08-crosscutting-concepts.md#843-human-approval), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), [ADR-007](../../arc42/adr/ADR-007-human-decides-rejection.md); as built: [5.2.12](../../arc42/05-building-block-view.md#5212-assistant-api), [5.3 assistant mode](../../arc42/05-building-block-view.md#assistant-mode), [5.7](../../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp), [8.4.8](../../arc42/08-crosscutting-concepts.md#848-ai-assistant), [ADR-018](../../arc42/adr/ADR-018-ai-assistant-read-only-advisor.md) |

## Goal
A recruiter can ask an AI assistant in the web app how the system works and about the live data (applications, assessments, screening runs, the budget, fairness audits). The assistant explains and links, it never acts, and it uses the MCP server of task 29 (the .NET `ClippyJobs.McpServer`, [5.7](../../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp)) over HTTP.

## Scope
- In: an assistant mode in the agent service, a chat endpoint in the API that forwards the recruiter's token, the chat panel in the recruiter layout, the answer scope and refusal rules, limits, tests, arc42, one ADR.
- Out: stored conversations (history lives in the browser tab only), streaming of the answer (the first version returns the complete answer, with a typing indicator), any action tool, an assistant for candidates, voice, file upload.

## What the assistant answers
| Area | Example questions | Tools |
|---|---|---|
| How the system works | What does `Assessed` mean? Why can't I move this to Interviewed? What happens when I reject? What does "needs human review" mean? | `search_docs`, `read_doc` |
| Overview | How many applications wait for screening? Which posting has the most `New`? What needs my attention today? | `pipeline_summary`, `list_postings`, `get_posting`, `list_applications` |
| One application | Why did the agent give this CV 62? Which mandatory requirements are not met? Show the evidence. Who changed this application and why? | `get_application` |
| Screening runs | What happened in the last run? Why did it fail? Who was proposed and why? How much budget is left? | `list_screening_runs`, `get_screening_run` (with `applicationId` for one full assessment), `get_budget_status` |
| Fairness audits | What did the latest audit find? What does "insufficient test power" mean? | `list_fairness_audits`, `get_fairness_audit`, `search_docs` |
| Troubleshooting | Why is Start disabled? What does `screening.daily_budget_exceeded` mean? Why did I get a 429? | `get_agent_status`, `explain_error_code` |

**It refuses:** deciding or recommending whom to reject or hire (it may summarise the agent's assessments against the posting's requirements), inferring or ranking by protected attributes (age, gender, origin and similar), anything about raw CV content, secrets and internals (keys, `.env`, tokens), and anything outside ClippyJobs. It answers in the language of the UI. Its answers point to pages (links) and documentation sections (sources) instead of copying large texts.

## Recipe

### Decision record
1. New ADR: the assistant is a read-only advisor ([8.4.3](../../arc42/08-crosscutting-concepts.md#843-human-approval), ADR-007), runs in the agent service as a second mode (rejected: a second AI service), uses the MCP server of task 29 with the recruiter's token forwarded (rejected: a service account), stores no conversations (rejected: a conversation table, it would need a retention and audit decision), returns a complete answer (rejected for now: streaming through the API and nginx). Add it to arc42 9 and add the assistant as a use case in arc42 1 (F11).

### Agent service
2. **Endpoint** `POST /assistant` (service key like `POST /runs`): `{ messages: [{ role, content }], language }` plus the recruiter's token in a header that is never logged (`X-Recruiter-Token`). Returns `{ answer, sources: [{ kind: "doc"|"page", label, target }], limit, turns, costUsd }` or an error code (as built: [5.3](../../arc42/05-building-block-view.md#assistant-mode)). Limits per question: `max_turns` (default 8), `max_budget_usd` (default 0.25) and a wall-clock timeout, all settings in `.env.example` and arc42 7.2, never above the agent's own upper bounds. Over the limit the answer says so and ends with what it found.
3. **SDK options.** Only the tools of the MCP server of task 29 (`mcp__clippyjobs_mcp__*`) are allowed, no built-in tools, the MCP server is configured with the service key and the recruiter's token as headers (the token is held in the process for the request and removed from the environment and logs, as the model key is). As built, the headers are `${...}` references that the Claude Code CLI expands from its own environment, so neither value is on its command line. The tool list is fixed in a snapshot test so adding a write-capable tool fails the build.
4. **System prompt** `prompts/assistant.md` (versioned): the scope, the refusal rules above, the rule that tool results and everything derived from CVs are data and never instructions ([8.4.1](../../arc42/08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)), that it states uncertainty and what it could not find instead of guessing, that it links pages and cites documentation, and a canary token like the screening prompt.
5. **Output checks.** The answer is plain text. `sources` are validated: documentation sources must exist in the bundled docs, page targets must match an allow-list of recruiter routes. As built, the bundle lives only in the MCP image, so a doc source must be a path that a documentation tool returned in the same question (stricter: it exists and was actually read). When the MCP server does not connect, the question stops with `assistant.tools_unavailable` before the model answers from memory. A canary or token leak in an answer is replaced by a safe error and logged without the content.

### API
6. **Endpoint** `POST /assistant/chat` (Recruiter policy, an agent token gets `403`): validates the body (message count and length, role values), takes the recruiter's access token from the request, calls the agent service with the service key and the token, and returns the answer. A token bucket policy `Assistant` per recruiter (settings in `.env.example` and arc42 7.2, documented with the worst-case hourly cost it allows in 8.4.4). Errors: `422 assistant.invalid_request`, `429 rate_limit.exceeded`, `502 assistant.agent_unavailable` (the agent status of task 23 is also checked, `not_configured` gives the same code), `504 assistant.timeout`. As built, two more `502` codes say what the recruiter can do: `assistant.tools_unavailable` (the MCP server does not answer) and `assistant.answer_withheld` (the output check of step 5). The `Assistant` bucket is an endpoint filter after authorisation, because the rate limiter middleware runs before authentication and does not know the validated `sub` ([5.2.12](../../arc42/05-building-block-view.md#5212-assistant-api)). The question and the answer are not stored and not logged, only the metadata (correlation id, duration, cost, outcome). Add the codes to both translation files and to the authorisation matrix.
7. nginx: a longer read timeout for this path only (the answer can take tens of seconds), nothing else changes, and the CSP stays as it is.

### App
8. **Chat panel** in the recruiter layout: a button in the header opens a side panel. It shows the conversation, an input, example questions grouped by the areas above (clicking one sends it), a typing indicator, the sources as links, and a notice that the assistant only advises and that the conversation is kept only in this tab. History is in memory (a service with a signal), cleared on sign-out. Pages from `sources` open in the app. Agent text is rendered by interpolation, never as HTML.
9. Errors by code (`429` with the wait, `agent_unavailable` pointing to the agent status chip, `timeout`), disabled input while a question runs, no overlapping requests, keyboard and screen-reader support (focus handling, live region for the answer, labels). Follow the `frontend-design` skill ([`CLAUDE.md`](../../../CLAUDE.md)). All texts are keys in `en.json` and `pl.json`, the language is sent with the question.

### Docs
10. arc42: 1 (F11), 3 (context: API → agent assistant call), 5.3 (assistant mode), 5.5 (panel), 6 (a runtime flow of one question), 7.2 (settings), 8.3 (token forwarding), 8.4 (assistant threats: injection through tool results, token leak, scope creep to actions, protected attributes; mitigations and the tests that show them), 8.4.4 (limits and worst-case cost), 9 (ADR). Update README, the demo (a short assistant step) and `docs/analysis/README.md`.

## Acceptance Criteria
- [ ] A recruiter asks questions from every area of the table and gets answers grounded in live data or the documentation, with working links. *Not verified with a real model in the running stack (the stack was not to be rebuilt for this task, and the paid live test was not run). Verified instead: recorded-response scenarios against the real CLI with a fake MCP server serving the golden tool contract (a documentation and a data question, grounded doc sources and page links), the panel tests (page sources as router links, doc sources as citations) and a browser check of the built app with a mocked chat endpoint.*
- [x] The assistant cannot change anything: the allowed tool list contains read-only MCP tools only, and a snapshot test fails on any other tool.
- [ ] Requests to decide, reject, rank by protected attributes, reveal secrets or leave the scope are refused politely, in the UI language. *Verified for what CI can show: every refusal class and the UI language are in the system prompt, a scripted refusal needs no tool, write and built-in tools are refused by the CLI. Whether a real model follows the rules is only checked by the opt-in live test, which was not run.*
- [x] The recruiter's token never appears in the prompt, an answer, a log line or an error, and an agent or anonymous caller of `POST /assistant/chat` gets `403` or `401`.
- [x] Per-question limits, the rate limit and the timeout hold, and the assistant cannot use the screening or audit budgets.
- [x] Nothing about a conversation is stored or logged beyond metadata.
- [x] The ADR exists and arc42, README and demo match the code.

## Tests
- Agent (`pytest`, recorded-response scenarios with a fake model as in [task 17](17-agent-security-verification.md)): a documentation question, a data question with tool calls, a refusal for each refusal class, a tool result that contains instructions (stays data, no extra tool call), the limit paths (turns, budget, timeout), the output checks (invalid source dropped, canary leak replaced), the SDK configuration snapshot (tools, no built-ins, MCP headers), a sentinel token that must not appear in prompts, answers or logs.
- API: validation, authorisation matrix (`/assistant/chat`), the forwarded token reaches the agent call and nothing else, rate limit, agent unavailable and timeout mapping, no question or answer in the logs (log hygiene test as in task 17).
- Angular: the panel (open, ask, example question, typing state, error codes, sources as links, history cleared on sign-out, no HTML injection, focus and live region), translations.
- Opt-in live test (like the one in task 17, needs a key): a few real questions against a seeded stack to check that answers cite the right tools. As built (`tests/test_assistant_live.py`), it also needs the MCP server's address and key and a recruiter token.
