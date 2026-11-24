# 05 – App Shell and Routing

| | |
|---|---|
| **Branch** | `feature/app-shell-routing` |
| **Depends on** | 02 |
| **Unlocks** | 06 |
| **arc42** | [5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers), [3.2](../../arc42/03-context-and-scope.md#32-technical-context) |

## Goal
The Angular app has two shells, a public careers area and a recruiter area, plus shared infrastructure for HTTP calls and error display. Later tasks only add feature pages.

## Scope
- In: layouts, routes, HTTP error handling, ProblemDetails model, environment config, basic styling.
- Out: authentication (task 06), feature pages.

## Recipe

### App
1. Folder structure under `src/app/`:
   - `core/` (singletons: http interceptors, error handling, models),
   - `shared/` (reusable presentational components),
   - `features/careers/`, `features/recruiter/` (lazy-loaded route groups).
2. Routes (`app.routes.ts`):
   - `''` → redirect to `careers`,
   - `careers` → `PublicLayoutComponent` with lazy child routes (placeholder page),
   - `recruiter` → `RecruiterLayoutComponent` with lazy child routes (placeholder dashboard), guarded in task 06,
   - `**` → not-found page.
3. Layouts: public header (company name, "Open positions") and recruiter layout (side navigation: Job postings, Pipeline, Screening, Interviews, Fairness audits). Use SCSS variables for colours and spacing in `styles.scss`.
4. `core/http/`:
   - `ProblemDetails` interface (`title`, `status`, `detail`, `code`, `correlationId`, `errors`),
   - `errorInterceptor` (functional `HttpInterceptorFn`) that maps errors to a `NotificationService` (toast or banner) and shows the `correlationId` for 5xx responses,
   - `provideHttpClient(withInterceptors([...]))` in `app.config.ts`.
5. API base URL: relative `/api` (nginx proxy). For `ng serve`, add `proxy.conf.json` mapping `/api` → `http://localhost:5000` with the prefix rewritten, and `/idp` → `http://localhost:5001`.
6. Accessibility basics: semantic landmarks, focus-visible styles.

## Acceptance Criteria
- [ ] `/careers` and `/recruiter` render their layouts, and unknown routes show the not-found page.
- [ ] A failed HTTP call shows a user-friendly message with the correlation id.
- [ ] Lint, type checking and tests pass in CI.

## Tests
- Component tests for both layouts and the not-found page.
- Interceptor test: a 500 ProblemDetails response triggers the notification with the correlation id.
