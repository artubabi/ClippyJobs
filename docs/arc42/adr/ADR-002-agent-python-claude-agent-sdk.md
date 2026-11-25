# ADR-002: Agent as a Separate Python Service on the Claude Agent SDK

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
The agent must be built on an agent SDK with custom tools, not as a single model call. The Claude Agent SDK is available for Python and TypeScript, not for .NET. The options considered were a TypeScript service, a Python service, a custom loop in .NET (Anthropic C# SDK) and Microsoft Agent Framework.

## Decision
The agent is a separate service, `clippyjobs-agent`, written in Python on `claude-agent-sdk` and using the Claude Sonnet model. ClippyJobs tools are defined as an in-process MCP server (`create_sdk_mcp_server`). The SDK manages the agent loop, the limits (`max_turns`, `max_budget_usd`) and the list of allowed tools. The service exposes a small HTTP interface for starting runs.

## Consequences
- (+) A proven agent loop with tool handling and cost and step limits out of the box.
- (+) Isolation: the model API key and outbound Internet traffic exist in a single container.
- (−) A third technology stack (Python) next to .NET and Angular, with its own lint, type checking and tests in CI.
- (−) Network communication between the API and the agent requires authentication in both directions (see ADR-003).
