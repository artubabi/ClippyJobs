# 27 – Remove `params` from the Code

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/remove-params` |
| **Depends on** | 18 |
| **Unlocks** | – |
| **arc42** | [2.4](../../arc42/02-architecture-constraints.md#24-conventions) (row *No `params`*) |

## Goal
The code follows the convention *No `params`* ([arc42 2.4](../../arc42/02-architecture-constraints.md#24-conventions)): methods take collections instead of the `params` keyword, and a source scan keeps it that way.

## Scope
- In: every `params` parameter in `ClippyJobsApi/` (source and tests), call sites, a source-hygiene test.
- Out: command-line arguments handed to an entry point by Docker or the shell (`string[] args` of `Main`, `AuditArguments`, the IdP `hash` and `generate-key` helpers): they stay arrays. No behaviour change.

## Background
A search for `params` in `ClippyJobsApi/` finds these usages (line numbers drift, search again before starting):

| Where | Usage | Change |
|-------|-------|--------|
| `ClippyJobs.Hosting/RateLimiting/RateLimitingExtensions.cs` (two methods) | `params RateLimitPolicy[] policies` | `IReadOnlyList<RateLimitPolicy>`. Callers in the `Program.cs` of the API and the IdP pass `[new RateLimitPolicy(...)]`. If task 26 is merged first, the file is in `ClippyJobs.Common`. |
| `ClippyJobs.SyntheticData/Randomness/DeterministicRandom.cs` | `Derive(int seed, params string[] parts)` | `IReadOnlyList<string> parts`, update the call sites (about 10). |
| `ClippyJobs.DbMigrator/LoggerUpgradeLog.cs` (six methods) and the log in `ClippyJobs.TestSupport/SqlServerFixture.cs` (six methods) | `params object[] args` on the implementation of the DbUp `IUpgradeLog` | Omit the keyword. `params` is not part of a method signature, so the implementations still satisfy the interface, and callers use the interface. Keep `object[] args`. |
| Tests | `params (string Name, object Value)[] parameters` in `AuditHarness`, `AgentSecurityTests`, `ShortlistEndpointsTests`, `PublicEndpointsTests`, `ScreeningEndpointsTests` | `IReadOnlyList<(string Name, object Value)>`, callers pass `[("@id", id)]`. |
| Tests | `params string[] roles` in `TestTokens.Create`, `ClippyJobsApiFactory.CreateAuthenticatedClient`, `CurrentActorAccessorTests` helpers | `IReadOnlyList<string> roles`. |
| Tests | `params Guid[] applicationIds` (`ShortlistEndpointsTests`, `ScreeningRunTests`), `params ProtectedCharacteristic[]` (`FairnessAuditRunTests`), `params ScreeningRun[]` (`ScreeningRunQueryServiceTests`), `params object[] metadata` (`AuthorizationMatrixTests`), `params string[] trustedProxies` (`ForwardedHeadersTests`), `params string[] excluded` and `params string[] forbidden` (`SourceHygieneTests`) | Collection parameter, collection expressions at the call sites. |
| Tests | `[Theory]` methods with `params string[]` (`CurrentActorAccessorTests`, `AuditArgumentsTests`) | Take `string[]` and give the data with `[MemberData]` (a static member that returns the arrays), because `InlineData` relies on the `params` form. |

## Recipe
1. Search again: `grep -rnw params ClippyJobsApi --include=*.cs` (and the Angular and Python parts, which should have none).
2. Change each usage as in the table. Prefer `IReadOnlyList<T>`. Use `IEnumerable<T>` only where a lazy sequence is a reasonable argument. Do not change a method into a `List<T>` parameter. Call sites use collection expressions (`[a, b]`).
3. Constructors with primary constructors that used `params` (`FakeRuns(params ScreeningRun[] runs)`) take `IReadOnlyList<ScreeningRun> runs`.
4. **Enforce the rule.** Add a test to the source-hygiene tests (the pattern of [task 17](17-agent-security-verification.md), `SourceHygieneTests`) that scans `ClippyJobsApi/src` and `ClippyJobsApi/tests` for the word `params` as a parameter modifier (regex `\bparams\s+[\w(]`, which also catches tuple-array and `ReadOnlySpan<T>` forms, ignoring `bin`, `obj`, comments and string literals the same way the existing scans do) and fails with the file and line. There is no allow-list: the entry-point `args` arrays do not use the keyword.
5. Docs: the rule is already in arc42 2.4. Check the code conventions mentioned in task files and in [`CLAUDE.md`](../../../CLAUDE.md) only link to 2.4 and do not repeat it.

## Acceptance Criteria
- [x] `grep -rnw params ClippyJobsApi --include=*.cs` finds no parameter modifier.
- [x] All callers compile and pass collection expressions.
- [x] The new source-scan test fails when a `params` parameter is added and passes on the code base.
- [x] No behaviour change: the full test suite passes without changed expectations (the theory data of the changed tests are equivalent).
- [x] Command-line argument handling is unchanged.

## Tests
- The source-scan test of step 4 (first red on a branch that still has `params`, then green).
- The existing suites (.NET build, unit, integration) and CI.
