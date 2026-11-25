# 02 – CI Pipeline

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/ci-pipeline` |
| **Depends on** | 01 |
| **Unlocks** | 05 (and quality gates for all later tasks) |
| **arc42** | [7.4](../../arc42/07-deployment-view.md#74-ci), [2.2](../../arc42/02-architecture-constraints.md#22-organisational-constraints) |

## Goal
Every pull request runs lint, type checking and tests for the .NET solution and the Angular app. The Python job is added in task 13.

## Scope
- In: GitHub Actions workflow, Angular ESLint setup, secret scanning.
- Out: deployment, the Python job.

## Recipe

### App
1. Add Angular ESLint: `ng add angular-eslint` (pin the version matching Angular 22). Fix any reported issues.
2. Add npm scripts in `ClippyJobsApp/package.json`:
   - `"lint": "ng lint"`
   - `"typecheck": "tsc -p tsconfig.app.json --noEmit && tsc -p tsconfig.spec.json --noEmit"`
   - `"test:ci": "ng test --watch=false"`
   - `"format:check": "prettier --check \"src/**/*.{ts,html,scss}\""`

### CI
3. Create `.github/workflows/ci.yml`, triggered on `pull_request` to `test` and `main` and on `push` to `test`:
   - **dotnet** job: `actions/setup-dotnet` using `ClippyJobsApi/global.json`, `dotnet restore`, `dotnet build --no-restore -warnaserror` (analysers act as lint), `dotnet test --no-build`.
   - **app** job: `actions/setup-node` (Node LTS, npm cache), `npm ci`, `npm run lint`, `npm run format:check`, `npm run typecheck`, `npm run test:ci`, `npm run build`.
   - **secrets** job: gitleaks (`gitleaks/gitleaks-action`) over the PR diff.
4. Use `concurrency` to cancel superseded runs.
5. Add a status badge to `README.md`.

## Acceptance Criteria
- [x] Opening the PR for this branch triggers the workflow, and all jobs are green.
- [x] A deliberately failing test or lint error makes the corresponding job fail (verify locally or with a throwaway commit that you revert).
- [x] The workflow does not need any repository secrets.

## Tests
- The workflow itself, run on the PR.
