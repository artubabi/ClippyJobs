# 25 – Header Alignment

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/header-alignment` |
| **Depends on** | 18 |
| **Unlocks** | – |
| **arc42** | [5.5](../../arc42/05-building-block-view.md#55-level-2--clippyjobsapp) |

## Goal
In the headers of both shells the text next to the brand sits on the same line as "ClippyJobs": "Recruiter panel" in the recruiter panel and "Open positions" on the careers portal.

## Scope
- In: the brand component and the two header stylesheets, tests, a check in a browser at desktop and phone width.
- Out: a new header design, new navigation entries, changes to the language switcher.

## Background
Both headers are flex rows with `align-items: center`:
- recruiter: `app-brand`, `<span class="title">`, language switcher and sign-out ([`recruiter-layout`](../../../ClippyJobsApp/src/app/features/recruiter/recruiter-layout/recruiter-layout.component.scss)),
- careers: `app-brand`, `nav` with the "Open positions" link, language switcher ([`public-layout`](../../../ClippyJobsApp/src/app/features/careers/public-layout/public-layout.component.scss)).

`center` aligns the boxes, not the text. The brand is bold, in `--text-lg` and next to a 2.2 rem tall rotated paperclip ([`brand.component.scss`](../../../ClippyJobsApp/src/app/shared/brand/brand.component.scss)), the neighbouring text is smaller, so the baselines differ. A plain `align-items: baseline` does not work either, because an SVG has no text baseline and would pull the brand text down.

## Recipe
1. **Reproduce.** Open `/recruiter` (signed in) and `/careers` at desktop width and at phone width (below 48 rem, where the careers header wraps). Note the offset in both.
2. **Brand component.** Make the brand's text the baseline of the whole brand: take the SVG out of the baseline calculation (for example `align-self: center` on the SVG inside the anchor, or position it so it does not take part) and let the text define it. The brand stays one component used by both shells.
3. **Headers.** Use baseline alignment for the brand and the text next to it in both headers (`align-items: baseline` on the row, with the language switcher and the sign-out button kept visually centred, for example in a wrapper with `align-self: center`). Do not fix it with magic pixel offsets.
4. **Phone width.** When the careers header wraps, the second row must stay aligned and keep its spacing.
5. **Follow the `frontend-design` skill** ([`CLAUDE.md`](../../../CLAUDE.md)). Use the spacing and type tokens of `src/styles.scss`, no new hard-coded sizes.
6. **Docs.** 5.5 only if the structure of the header changes (a sentence on how the baseline is shared). Otherwise nothing to update.

## Acceptance Criteria
- [x] "ClippyJobs" and "Recruiter panel" share one text baseline on the recruiter panel at desktop and phone width.
- [x] "ClippyJobs" and "Open positions" share one text baseline on the careers portal at desktop and phone width.
- [x] The language switcher and the sign-out button stay aligned with the row.
- [x] The paperclip keeps its size and angle.
- [x] Both languages (English and Polish) look right (careers header: see the known limitation below).

Verified in headless Chromium only (Playwright's build, over the DevTools protocol), in English and Polish, on `/recruiter` and `/careers`:
- At 1280 and 390 px against the running stack, signed in for the recruiter panel: the first-line baselines of "ClippyJobs" and the neighbouring text differ by 0 px (before: 2 px at desktop, 10.4 px where the text wrapped at phone width), the switcher and sign-out centres equal the brand's centre on the row, and the paperclip's rendered box and rotation matrix are unchanged.
- At 320, 360, 390, 400, 440, 480, 520, 600, 800 and 1280 px against a static build with a test Recruiter token: the baseline difference is 0 px at every width in both languages and both headers, and no width scrolls horizontally. The recruiter title stays on one line at every width; the controls sit on the brand's row (centres equal) from 480 px in English and 520 px in Polish, and on a second row below that. At 480 px in Polish the first review round still broke "Panel rekrutera" into two lines with the controls 10 px below the brand centre, which `flex: 1 1 auto` on the title fixed.
- Known limitation, careers: at 440 px (both languages) and 480 px (Polish) "Open positions" / "Otwarte stanowiska" breaks into two lines with the switcher on the first row 10 px below the brand centre, and at 320 px (both) and 360 px (Polish) the link breaks into two lines with the switcher on a second row. The baseline difference is still 0 px. `flex: 1 1 auto` on the nav would keep the link on one line but push it onto its own row at 320–360 px (baseline difference 37.6 px), so the careers header is left as it is.

Not verified: Firefox and Safari, which are left for the user to confirm by eye.

## Tests
- Component tests for both layouts: the header renders the brand and the text in one baseline group (assert the structure and the classes the fix relies on, since jsdom cannot measure layout).
- Manual: measurements in a browser at the widths listed under the acceptance criteria, in both shells and both languages: baseline difference, control centres relative to the brand and horizontal overflow. They replace screenshots on the PR, because images cannot be attached from the command line. Screenshots before and after were taken and reviewed during the check but are not attached.
