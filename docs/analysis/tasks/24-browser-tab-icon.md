# 24 – Browser Tab Icon

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/browser-tab-icon` |
| **Depends on** | 18 |
| **Unlocks** | – |
| **arc42** | [5.5](../../arc42/05-building-block-view.md#55-level-2--clippyjobsapp), [8.4.6](../../arc42/08-crosscutting-concepts.md#846-browser-security-headers) |

## Goal
The browser tab, bookmarks and the home-screen shortcut show the ClippyJobs paperclip instead of the default Angular icon.

## Scope
- In: the icon files, the `<link>` tags in `index.html`, a check of caching and the content security policy, arc42.
- Out: a web app manifest or offline support, a new logo (the existing paperclip mark is reused), per-page or per-language icons.

## Background
`ClippyJobsApp/public/favicon.ico` is the icon of the Angular project template, linked from [`index.html`](../../../ClippyJobsApp/src/index.html) (`<link rel="icon" type="image/x-icon" href="favicon.ico" />`). The product already has a paperclip mark: the SVG in the `brand` component (`shared/brand/brand.component.html`) draws it with `currentColor`. The icon must come from that same drawing, so the logo exists once.

## Recipe
1. **Source drawing.** Create the icon SVG from the path of the brand component (same `d` attribute), with a fixed colour (the accent colour of `src/styles.scss`) on a transparent or paper-coloured background, so it reads on light and dark tab bars. The icon needs to stay legible at 16 px: check the stroke width and drop the page padding if it is thin. Follow the `frontend-design` skill ([`CLAUDE.md`](../../../CLAUDE.md)).
2. **Files in `ClippyJobsApp/public/`** (they are served by name from the app root):
   - `favicon.svg` (modern browsers),
   - `favicon.ico` replaced by a multi-size file (16, 32, 48 px) for older browsers and for requests to `/favicon.ico`,
   - `apple-touch-icon.png` (180 px).
   Generate the PNG and ICO from the SVG with a free tool and commit the results. The generation script is committed as [`ClippyJobsApp/tools/generate-icons.py`](../../../ClippyJobsApp/tools/generate-icons.py), not added as a build step.
3. **`index.html`.** Replace the single `rel="icon"` link by `<link rel="icon" href="favicon.svg" type="image/svg+xml">`, `<link rel="icon" href="favicon.ico" sizes="32x32">` and `<link rel="apple-touch-icon" href="apple-touch-icon.png">`. Keep `<title>`.
4. **Headers and caching.** The files keep their names across builds, so nginx serves them with `no-cache` and browsers revalidate (the `location /` block in `nginx.conf`). Check that the CSP ([8.4.6](../../arc42/08-crosscutting-concepts.md#846-browser-security-headers)) allows the icons (`img-src 'self'`). Do not loosen the policy. Mention in the PR that browsers cache favicons aggressively, so a hard refresh or a new tab may be needed to see the change.
5. **Docs.** One sentence in 5.5 (assets and the brand mark): the tab icon is derived from the brand mark. Check README and `docs/demo.md` for screenshots or text that mention the icon.

## Acceptance Criteria
- [ ] The tab, bookmark and shortcut show the paperclip in Chrome, Firefox and Safari. Verified automatically in Chromium only: headless Chromium 159 (Playwright's build, driven over the DevTools protocol) opened the running app at `http://localhost:8080/`, requested `favicon.svg` as its tab icon by itself, and every `link[rel~=icon]` and `apple-touch-icon` href loaded with `200`, the right content type and `no-cache` and decoded as an image (SVG, ICO 48 px, PNG 180 px). Not verified: the visible tab, bookmark and home-screen shortcut in Firefox and Safari, and a dark browser theme; these are left for the user to confirm by eye.
- [x] The icon is legible at 16 px, on a light and on a dark tab bar.
- [x] `/favicon.ico` and `/favicon.svg` return `200` with the right content type, and the CSP is unchanged.
- [x] The brand component and the icon use the same drawing.
- [x] No Angular icon remains in `public/` or in the built output.

## Tests
- Angular/build: the built `dist` contains the three files and `index.html` links them (a small test or build check).
- Manual: open the app in the three browsers and a dark theme, and request `/favicon.ico` from the running container with `curl -I` (documented in the PR description).
