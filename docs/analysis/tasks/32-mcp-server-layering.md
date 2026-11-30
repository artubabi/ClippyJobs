# 32 – MCP Server Layering

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/mcp-layering` |
| **Depends on** | 29, 26 |
| **Unlocks** | – |
| **arc42** | [2.4](../../arc42/02-architecture-constraints.md#24-conventions), [5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers), [5.7](../../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp), [8.4.7](../../arc42/08-crosscutting-concepts.md#847-mcp-server), [ADR-014](../../arc42/adr/ADR-014-common-libraries-abstractions-and-implementation.md), [ADR-017](../../arc42/adr/ADR-017-read-only-mcp-server.md) |

## Goal
The MCP server follows the same architecture and code rules as the `.Core` projects and the identity provider: `ClippyJobs.McpServer.Domain`, `.Application`, `.Infrastructure` and a thin `.Api` host. The use cases of the tools sit in small Application services, the host only speaks the MCP protocol, and the dependency direction is the one of [arc42 5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers).

## Scope
- In: the split of `ClippyJobs.McpServer` into four projects, the new tests per layer, Dockerfile, solution, arc42 and `docs/analysis`.
- Out: **no change of behaviour.** Tool names, descriptions, input schemas, annotations (`tool-contract.json`), result and error JSON, error codes, limits, rate limits, time-outs, service key and token handling, logging, configuration keys (section `Mcp`, `MCP_SERVICE_API_KEY`), the compose service and the documentation bundle stay as they are. No new tool, no new package, no change to the API or the agent. No new ADR: this applies [ADR-001](../../arc42/adr/ADR-001-modular-core-clean-architecture.md) and [ADR-014](../../arc42/adr/ADR-014-common-libraries-abstractions-and-implementation.md) to another host, and the placement is recorded in 5.7 (the same way task 31 did for the IdP).

## Background
`ClippyJobs.McpServer` is one project of about 1,500 lines that mixes everything the conventions in [2.4](../../arc42/02-architecture-constraints.md#24-conventions) keep apart (*Core split*, *Dependency inversion*, *Small services*). The "Non-core functionality" row only says "separate projects", and the host references `ClippyJobs.Common` only:
- `Tools/*Tools.cs` hold the MCP attributes **and** the use cases (for example `pipeline_summary` reads a posting, then the dashboard, and combines both; the documentation tools apply result caps and error rules).
- `Api/ClippyJobsApiClient` (HTTP, Polly resilience, size limit) is called directly by `ApiTool`, with no port.
- `ApiTool` and `ToolResults` build the MCP SDK type `CallToolResult`, so the rules for failure mapping, forbidden fields and the result wrapper are welded to the SDK.
- Pure logic (`ServiceKey`, `JsonShape`, `Projections`, `MarkdownDocument`, `DocumentationLibrary` scoring and search, `ErrorCodeSyntax`) sits next to ASP.NET Core and file-system code.
- `McpServerSettings` carries the settings of every concern in one class.

The model is the identity provider after [task 26](26-identity-provider-layering.md) and [task 31](31-idp-endpoints-and-commands.md): Domain and Application depend on `Common.Abstractions` only (no packages in Domain; in Application only the `Microsoft.Extensions` DI, options and logging abstractions, as in `Core.Application`), Infrastructure holds the adapters, the host maps endpoints. The MCP server stays **domain-agnostic about Core**: it must not reference any `Core` or `IdentityProvider` project and still reaches Core only through the API ([ADR-017](../../arc42/adr/ADR-017-read-only-mcp-server.md)).

There is no persistence, so there is no entity, repository or unit of work here. "Domain" holds what is pure and stable (the rules and ports), not a database model. Do not invent aggregates to fill the layer.

## Recipe (Domain and Application logic test-first)

### Rename and skeleton (own commit, `git mv`, so history follows the files)
1. Rename `ClippyJobs.McpServer` to **`ClippyJobs.McpServer.Api`** (folder, project file, `AssemblyName`, `RootNamespace`), the way `IdentityProvider.Api` is named. Update `ClippyJobsApi.slnx`, the test project reference, `Dockerfile.mcp` (`COPY`, `restore`, `publish`, `ENTRYPOINT` and the `HEALTHCHECK` command that runs `dotnet ClippyJobs.McpServer.Api.dll healthcheck`), `Dockerfile.mcp.dockerignore`, `.github/workflows/ci.yml` and every other mention (`grep -rn "ClippyJobs.McpServer"`). Namespaces change in the next steps, when each type moves. The `docs-bundle` content items stay in the host project, because the host publishes them.
2. Create the three new projects (net10.0, `RootNamespace` as the project name) and add them to the solution and to `Dockerfile.mcp` (restore and build before the host): `ClippyJobs.McpServer.Domain`, `ClippyJobs.McpServer.Application`, `ClippyJobs.McpServer.Infrastructure`.

### Domain (`ClippyJobs.McpServer.Domain`, references `Common.Abstractions`, **no packages**)
3. Move the pure types unchanged except for the namespace, each with its tests first or moved with it:
   - `ServiceKey` (constant-time comparison on hashes),
   - `JsonShape` and `Projections` (the allow-lists), `ApplicationStage`,
   - `MarkdownDocument`, `DocumentationLibrary` (constructor, search, section lookup, error-code tables) and its records, `ErrorCodeSyntax`. The static `DocumentationLibrary.Load(root)` reads files, so it moves to Infrastructure (step 8), the library itself is built from `MarkdownDocument`s,
   - `ApiOutcome` and `ApiResponse`,
   - the forbidden-field rule: `ApiTool.ForbiddenFields` and `RemoveForbidden` become a small `ForbiddenFieldFilter` (pure `JsonNode` function). They are the second guard of [8.4.5](../../arc42/08-crosscutting-concepts.md#845-data-protection-and-privacy) and must not depend on the MCP SDK.
4. **Ports** (interfaces live in Domain, [2.4](../../arc42/02-architecture-constraints.md#24-conventions) *Dependency inversion*):
   - `IRecruiterApi` with `GetAsync(relativePath, cancellationToken)` returning `ApiResponse`. It has **only** `GET`, so the read-only rule is part of the contract, not a handler detail,
   - `IRecruiterTokenSource` (the recruiter's bearer token of the current request).
   Names stay generic and technical, no Core types.

### Application (`ClippyJobs.McpServer.Application`, references Domain)
5. The neutral result: `ToolOutput` (text, `IsError`), and `ToolOutputFactory` (the code of `ToolResults`: the `clippyjobs.data` / `clippyjobs.error` wrapper, the notices, the `result_too_large` rule, `UnicodeRanges.All` encoder), with `MaxResultCharacters` from its own options class `ToolLimits`. No MCP SDK type appears in this project.
6. One small service per use case group, each depending on `IRecruiterApi` and `ToolOutputFactory` (and each tested against a fake `IRecruiterApi`):
   - `ApiReader` (replaces `ApiTool`): one read, forbidden fields removed, every failure mapped to the existing codes (`auth.unauthenticated`, `auth.forbidden`, the API's `code` for `404`, `rate_limit.exceeded`, `upstream_error`, `upstream_unavailable`, `upstream_response_too_large`, `upstream_rejected`), the optional projection,
   - `PostingReadService` (`list_postings`, `get_posting`),
   - `PipelineReadService` (`pipeline_summary`, `list_applications`, `get_application`: the posting-then-dashboard combination and the six-stage fill),
   - `ScreeningReadService` (`list_screening_runs`, `get_screening_run` with the optional application detail, `get_budget_status`),
   - `FairnessReadService` (`list_fairness_audits`, `get_fairness_audit` with the page of pairs, `get_agent_status`),
   - `DocumentationReadService` (`search_docs`, `read_doc`, `explain_error_code`: argument checks, the envelope reserve and excerpt rules now in `DocumentationTools`).
   Methods take plain values (ids as `Guid`, `ApplicationStage?`) and return `ToolOutput`. Keep services cohesive: do not merge them into one "tool service".
7. `AddMcpServerApplication()` registers them (DI abstractions only).

### Infrastructure (`ClippyJobs.McpServer.Infrastructure`, references Application and `ClippyJobs.Common`)
8. Adapters, code moved unchanged:
   - `ClippyJobsApiClient : IRecruiterApi` (token from `IRecruiterTokenSource`, correlation id from `ICorrelationIdAccessor`, size limit, `ApiResponse` mapping) and `ReadOnlyGuardHandler`,
   - the typed `HttpClient` registration: base address, no redirects, `RemoveAllLoggers()` (keep the comment about the token in Trace logs), the standard resilience handler with the time-outs and the retry rule of [5.7](../../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp) (the `ConfigureResilience` code),
   - `DocumentationLoader` (the file reading of `DocumentationLibrary.Load`, the "server does not start without the files" rule),
   - the options `ApiClientSettings` (`ApiBaseUrl`, `MaxApiResponseBytes`) bound to the same `Mcp` section, with data-annotation validation on start,
   - `AddMcpServerInfrastructure(configuration)`.
   Package: `Microsoft.Extensions.Http.Resilience` moves here from the host.

### Api (`ClippyJobs.McpServer.Api`, the host)
9. The host keeps only protocol and HTTP concerns: `Program`, `McpEndpoint` (the composition: guard, rate-limit policies, request timeout, health check, `AddMcpServer`, `MapMcp`), `McpRequestGuard`, `RecruiterPartition` (the JWT `sub` read stays here, it is a rate-limit detail and the only user of `Microsoft.IdentityModel.JsonWebTokens`), `ToolCallFilter`, `HealthProbe`, `RecruiterTokenAccessor : IRecruiterTokenSource` (it needs `HttpContext`), and the host settings (`ServiceApiKey`, `RequestTimeoutSeconds`, the same `Mcp` section).
10. The `*Tools` classes stay in the host as the MCP adapters: the attributes, names, descriptions, `[Description]`s and parameter types are unchanged (a test pins them), every method is one call to an Application service plus a mapper `ToolOutput` → `CallToolResult`. Remove `ApiTool` and `ToolResults`.
11. `Program.cs` calls only the three `Add…` extensions and the mapping extension. The host references Application and Infrastructure (composition root) and keeps the `ModelContextProtocol.AspNetCore` package. The only project that references the MCP SDK is the host.

### Tests (mirror Core and the IdP)
12. `ClippyJobs.McpServer.Domain.Tests` (the tests of the moved pure types: service key, shapes, documentation search and sections, error code syntax, forbidden fields) and `ClippyJobs.McpServer.Application.Tests` (services against a fake `IRecruiterApi`, `ToolOutputFactory`), each with an `ArchitectureTests` like those of the IdP: Domain has no package and references `Common.Abstractions` only; Application references Domain and only the `Microsoft.Extensions` DI, options and logging abstractions (allow-list). Add both projects to the solution and CI.
13. The existing `ClippyJobs.McpServer.Tests` stays the integration and contract suite (MCP endpoint, guard, rate limit, time-outs, read-only, prompt-injection, tool contract, DTO contract, documentation). **Its expectations do not change**, only `using`s and type names. Tests that cover one moved type only (for example `ServiceKey` in `HygieneTests`, or parts of `ApiToolsTests`) move to the matching layer's test project. Source-scan tests that read a file by path (`SourcePath("Security", "ServiceKey.cs")`) follow the file.
14. Two more architecture tests (in the integration suite or a layer project): no `Core` or `IdentityProvider` project is referenced by any `McpServer` project (a solution-wide reference check), and the host is the only project that references `ModelContextProtocol`.

### Docs
15. arc42:
    - 2.4 *Non-core functionality*: the MCP server is a host with its own Domain, Application and Infrastructure like the IdP,
    - 5.1: the table row and the diagram (the row now says it references `Common.Abstractions` and `Common` through its layers and no Core project), and "Domain and Application depend only on `Common.Abstractions`",
    - 5.7: the diagram (layers instead of one box), a table of the four projects and what each holds, the sentence "It references only `ClippyJobs.Common`" and the "MCP Server Implementation" rows that name classes (`ApiTool`, `ToolResults`, `ClippyJobsApiClient`, `DocumentationLibrary`),
    - 7.1: project name, entry point and health check of `Dockerfile.mcp`,
    - 8.4.7 and the test table 8.5.3 (project names and the new layer tests),
    - the glossary and every other mention (`grep -rn "McpServer" docs`).
16. `docs/analysis/README.md`: the layout, the task table, the dependency graph, the parallel table and the baseline row *MCP server* (project names). Tasks 29 and 30 describe the state at their time and stay as they are.

## Acceptance Criteria
- [x] `ClippyJobs.McpServer.Domain`, `.Application`, `.Infrastructure` and `.Api` exist with the dependency direction of arc42 5.1. Domain has no package reference, Application references only the `Microsoft.Extensions` DI, options and logging abstractions, and neither references the MCP SDK, ASP.NET Core, Polly or `HttpClient` types.
- [x] No class outside Infrastructure uses `HttpClient` to call the API (the host's `HealthProbe` requests its own `/health`), and `IRecruiterApi` offers `GET` only.
- [x] The tool classes contain no use-case logic: each calls one Application service and maps its `ToolOutput`.
- [x] No `McpServer` project references a `Core` or `IdentityProvider` project, and only the host references `ModelContextProtocol`.
- [x] Behaviour is unchanged: `tool-contract.json` and all existing integration and contract tests pass with unchanged expectations, results and error JSON are byte-identical for the same inputs, configuration keys and `.env` are the same, and `docker compose up --build` starts `mcp` healthy.
- [x] The conventions of [2.4](../../arc42/02-architecture-constraints.md#24-conventions) hold in the new code: primary constructors, no `params`, no restating comments, no `[LoggerMessage]`, `var`, nullable without defensive checks.
- [x] arc42 (2.4, 5.1, 5.7, 7.1, 8.4.7, 8.5.3) and `docs/analysis` match the code, and `grep -rn "ApiTool\|ToolResults"` finds no stale mention in the docs.

## Tests
- Domain (test-first for anything new): `ServiceKey` (exact key, other case, shorter, longer, empty, null), `JsonShape` allow-lists and exclusions, forbidden fields at any depth, `MarkdownDocument` sections and anchors, `DocumentationLibrary` search scoring, caps and unique link-target lookup, `ErrorCodeSyntax`.
- Application (fake `IRecruiterApi`): every failure outcome and status maps to its code and message, a result over the limit gives `result_too_large`, `pipeline_summary` (unknown posting, draft with no row counts zero, six stages in order), `get_screening_run` with and without `applicationId`, fairness page bounds, documentation argument errors, the result wrapper (notice, data is JSON-encoded inside `data`).
- Infrastructure (through the integration suite, with `FakeApi`): the client sends the token and correlation id, refuses anything but `GET`, stops reading at the size limit, retries as before, the documentation loader fails start-up when files are missing.
- Architecture: Domain without packages, Application allow-list, no Core or IdP reference, MCP SDK only in the host.
- Existing suites unchanged: `ClippyJobs.McpServer.Tests` (endpoint, guard, rate limit, time-out, read-only, prompt injection, tool and DTO contracts, documentation), and the whole solution, `Dockerfile.mcp` and CI build.
