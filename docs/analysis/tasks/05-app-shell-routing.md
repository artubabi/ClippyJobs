# 05 – App Shell, Routing and Translations

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/app-shell-routing` |
| **Depends on** | 02 |
| **Unlocks** | 06 |
| **arc42** | [5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers), [3.2](../../arc42/03-context-and-scope.md#32-technical-context), [8.7](../../arc42/08-crosscutting-concepts.md#87-error-handling), [ADR-012](../../arc42/adr/ADR-012-error-handling-friendly-exception-codes.md) |

## Goal
The Angular app has two shells, a public careers area and a recruiter area. It has English and Polish translations with a language switcher, and shared infrastructure for HTTP calls and translated error messages. Later tasks only add feature pages and translation keys.

## Scope
- In: layouts, routes, Transloco setup, language switcher, HTTP error interceptor, ProblemDetails model, environment config, basic styling.
- Out: authentication (task 06), feature pages.

## Recipe

### App
1. Folder structure under `src/app/`:
   - `core/` (singletons: http interceptors, error handling, i18n, models),
   - `shared/` (reusable presentational components),
   - `features/careers/`, `features/recruiter/` (lazy-loaded route groups).
2. Routes (`app.routes.ts`):
   - `''` → redirect to `careers`,
   - `careers` → `PublicLayoutComponent` with lazy child routes (placeholder page),
   - `recruiter` → `RecruiterLayoutComponent` with lazy child routes (placeholder dashboard and one placeholder page per navigation entry, so the side navigation has no dead links; the pages and the placeholder component were replaced later, the dashboard by [task 23](23-recruiter-dashboard.md)), guarded in task 06,
   - `**` → not-found page.
3. **Translations** with Transloco (`@jsverse/transloco`, MIT):
   - `public/i18n/en.json` and `public/i18n/pl.json`. Every visible text is a key, with no hard-coded UI strings in templates.
   - default language from the browser (`pl` when it starts with `pl`, otherwise `en`), choice stored in `localStorage`,
   - language switcher (EN / PL) in both layouts,
   - `errors.unexpected_error` = "Something went wrong" / "Coś poszło nie tak", plus the generic codes from arc42 8.7 (`validation_failed`, `rate_limit.exceeded`, `auth.unauthenticated`, `auth.forbidden`),
   - a unit test asserting that `en.json` and `pl.json` have the same set of keys.
4. Layouts: public header (company name, "Open positions") and recruiter layout (side navigation: Job postings, Pipeline, Screening, Fairness audits). Use SCSS variables for colours and spacing in `styles.scss`.
5. `core/http/`:
   - `ProblemDetails` interface (`title`, `status`, `code`, `correlationId`, `errors`),
   - `errorInterceptor` (functional `HttpInterceptorFn`): translates `errors.<code>` and passes the message to a `NotificationService` (toast or banner). A missing key, a `500` or a network error shows `errors.unexpected_error` with the `correlationId`. Field errors (`errors`) are exposed so forms can show them next to the fields.
   - `correlationIdInterceptor` adds an `X-Correlation-Id` (UUID) to `/api` and `/idp` requests, so a network error without a response body can still show a reference ([arc42 8.7](../../arc42/08-crosscutting-concepts.md#87-error-handling)). The error interceptor only handles these backend URLs (so a failing translation file cannot loop),
   - `provideHttpClient(withInterceptors([...]))` in `app.config.ts`.
6. API base URL: relative `/api` (nginx proxy). For `ng serve`, add `proxy.conf.json` mapping `/api` → `http://localhost:5000` with the prefix rewritten, and `/idp` → `http://localhost:5001`.
7. Accessibility basics: semantic landmarks, focus-visible styles, `lang` attribute updated on language change.

## Acceptance Criteria
- [x] `/careers` and `/recruiter` render their layouts, and unknown routes show the not-found page.
- [x] Switching the language changes all visible texts, and the choice survives a reload.
- [x] A failed HTTP call shows the translated message for its code. An unknown code or a 500 shows "Something went wrong" / "Coś poszło nie tak" with the correlation id.
- [x] Lint, type checking and tests pass in CI.

## Tests
- Component tests for both layouts, the language switcher and the not-found page.
- Interceptor tests: known code → translated message, unknown code and 500 → generic message with correlation id.
- Translation key parity test.
