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

### Domain (`ClippyJobs.McpServer.Domain`, references `Common.Abstractions`, **no packages and no technical code**)
3. Only pure, typed concepts and the ports. No JSON, cryptography, HTTP or file code (a test checks the `using`s):
   - ports (interfaces live in Domain, [2.4](../../arc42/02-architecture-constraints.md#24-conventions) *Dependency inversion*): `IRecruiterApi` (`GetAsync` only, so the read-only rule is part of the contract, the body is `RawJson`), `IRecruiterTokenSource`, `IToolResultWriter`, `IResponseProjector`, `IPipelineReader`, `IDocumentationIndex`, `IServiceKeyVerifier`,
   - domain objects with the rules the tools had inline: `ToolError.Of(ApiResponse)` (what a failed answer means for a tool, only the API's code is passed on), `PipelineSummary` (six stages in order, zero for a missing one), `PairPage` (never negative, at most 50), `ExcerptBudget` (envelope reserve, shrink by a quarter down to a floor), `ErrorCodeSyntax`, `ApplicationStage`, `ToolNotices`,
   - the records of the documentation results, with the properties in the order of the tool result fields, so they are written as they are.

### Application (`ClippyJobs.McpServer.Application`, references Domain; package: the `Microsoft.Extensions` options abstraction only)
4. `ToolLimits` (the result limit) and thin services, each only calling ports and domain objects, no JSON and no mapping: `ApiReader` (read, remove forbidden fields through `IResponseProjector`, write data or the failure of `ToolError.Of`), `PostingReadService`, `PipelineReadService` (`pipeline_summary` reads the posting and the dashboard through `IPipelineReader` and writes a `PipelineSummary`), `ScreeningReadService`, `FairnessReadService`, `DocumentationReadService` (the shrinking loop over `ExcerptBudget`).
5. **No service registration in Application or Domain.** `DependencyInjection` exists in Infrastructure only (a test scans the sources for `IServiceCollection`).

### Infrastructure (`ClippyJobs.McpServer.Infrastructure`, references Application and `ClippyJobs.Common`)
6. The technical code behind the ports, moved from the old host and Domain: `Json/` (`JsonToolResultWriter`: the `clippyjobs.data` / `clippyjobs.error` wrapper and the result limit; `JsonResponseProjector` with `Projections`, `JsonShape` and `ForbiddenFieldFilter`; `JsonPipelineReader`), `Documentation/` (`MarkdownDocument`, `DocumentationLibrary : IDocumentationIndex`, `DocumentationLoader`), `Security/` (`ServiceKeyVerifier`, `ServiceKeySettings`), `Api/` (`ClippyJobsApiClient`, `ReadOnlyGuardHandler`, `ApiClientSettings`, the resilience pipeline).
7. `AddMcpServerInfrastructure(configuration)` is the only registration: options (`McpServerSettings`, `ApiClientSettings`, `ToolLimits`, `ServiceKeySettings`, validated on start, same `Mcp` section and messages), the adapters, `RecruiterTokenAccessor`, the Application services, the typed HTTP client and the MCP server with `ToolCatalog` and `ToolCallFilter`. Packages: `Microsoft.Extensions.Http.Resilience`, `ModelContextProtocol.AspNetCore`.

### Api (`ClippyJobs.McpServer.Api`, the host)
8. The host keeps only what is HTTP: `Program`, `McpEndpoint` (`AddMcpEndpoint`: rate-limit and time-out policies, health check; `MapClippyJobsMcp`), `McpRequestGuard` (takes `IServiceKeyVerifier`), `RecruiterPartition` and `HealthProbe`. `RecruiterTokenAccessor`, `ToolCallFilter`, `McpServerSettings` and the tool definitions live in Infrastructure.
9. **Fluent tool definitions instead of attributes.** `Infrastructure/Tools/ToolCatalog` lists the 14 tools with `ToolBuilder.Named(...).Describes(...).Takes([ToolArgument...]).Calls<TService>(...)`. `FluentTool : McpServerTool` builds the SDK tool, its annotations (always read-only) and its input schema from the definition, and `ToolArguments` reads a call's arguments (missing or malformed ones are `ArgumentException` or `JsonException`, so `ToolCallFilter` still answers `invalid_arguments`). The schema members are written in the order the SDK used, so `tool-contract.json` stays **unchanged**. The attribute-based `*Tools` classes are gone. The SDK has no fluent API, so this is a small layer of our own (the reason: the tool classes are no longer a mix of attributes, descriptions and calls).
10. `Program.cs` calls `AddMcpServerInfrastructure` and `AddMcpEndpoint` and maps the endpoint. Domain and Application do not reference the MCP SDK.

### Tests (mirror Core and the IdP)
11. `McpServer.Domain.Tests` (`ToolError`, `PairPage`, `ExcerptBudget`, `PipelineSummary`, `ErrorCodeSyntax`, architecture), `McpServer.Application.Tests` (the services against fake ports that record what they are given, architecture), `McpServer.Infrastructure.Tests` (writer, projector, pipeline reader, allow-lists, forbidden fields, documentation library, service key). Architecture tests: Domain has no package, no technical namespace and references `Common.Abstractions` only; Application references Domain only and the options abstraction only; only Infrastructure registers services; no `McpServer` project references Core or the IdP; Domain and Application do not reference `ModelContextProtocol`.
12. The existing `McpServer.Tests` stays the integration and contract suite; its expectations do not change, it now calls the services in-process and, with `FluentToolTests`, every kind of argument through the MCP client.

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
- [x] `ClippyJobs.McpServer.Domain`, `.Application`, `.Infrastructure` and `.Api` exist with the dependency direction of arc42 5.1. Domain has no package reference and no JSON, crypto, HTTP or file code, Application references only the options abstraction, and neither references the MCP SDK, ASP.NET Core, Polly or `HttpClient` types.
- [x] Service registration exists in Infrastructure only.
- [x] The tools are defined fluently in `ToolCatalog`, without attributes, and `tool-contract.json` is unchanged.
- [x] No class outside Infrastructure uses `HttpClient` to call the API (the host's `HealthProbe` requests its own `/health`), and `IRecruiterApi` offers `GET` only.
- [x] The Application services only call ports and domain objects: the JSON, mapping and rules sit in Infrastructure and Domain objects.
- [x] No `McpServer` project references a `Core` or `IdentityProvider` project, and Domain and Application do not reference `ModelContextProtocol`.
- [x] Behaviour is unchanged: `tool-contract.json` and all existing integration and contract tests pass with unchanged expectations, results and error JSON are byte-identical for the same inputs, configuration keys and `.env` are the same, and `docker compose up --build` starts `mcp` healthy.
- [x] The conventions of [2.4](../../arc42/02-architecture-constraints.md#24-conventions) hold in the new code: primary constructors, no `params`, no restating comments, no `[LoggerMessage]`, `var`, nullable without defensive checks.
- [x] arc42 (2.4, 5.1, 5.7, 7.1, 8.4.7, 8.5.3) and `docs/analysis` match the code, and `grep -rn "ApiTool\|ToolResults"` finds no stale mention in the docs.

## Tests
- Domain (test-first for anything new): `ServiceKey` (exact key, other case, shorter, longer, empty, null), `JsonShape` allow-lists and exclusions, forbidden fields at any depth, `MarkdownDocument` sections and anchors, `DocumentationLibrary` search scoring, caps and unique link-target lookup, `ErrorCodeSyntax`.
- Application (fake `IRecruiterApi`): every failure outcome and status maps to its code and message, a result over the limit gives `result_too_large`, `pipeline_summary` (unknown posting, draft with no row counts zero, six stages in order), `get_screening_run` with and without `applicationId`, fairness page bounds, documentation argument errors, the result wrapper (notice, data is JSON-encoded inside `data`).
- Infrastructure (through the integration suite, with `FakeApi`): the client sends the token and correlation id, refuses anything but `GET`, stops reading at the size limit, retries as before, the documentation loader fails start-up when files are missing.
- Architecture: Domain without packages, Application allow-list, no Core or IdP reference, MCP SDK only in the host.
- Existing suites unchanged: `ClippyJobs.McpServer.Tests` (endpoint, guard, rate limit, time-out, read-only, prompt injection, tool and DTO contracts, documentation), and the whole solution, `Dockerfile.mcp` and CI build.
