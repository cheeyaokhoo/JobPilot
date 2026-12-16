# Phase 5C Personal Matching frontend

The frontend uses the Phase 5B API exactly as documented in the [personal matching contract](phase-5-personal-matching-contract.md). No backend, prompt, schema, migration or contract change was made. On 2026-12-15 the runtime OpenAPI document (`/openapi/v1.json`, disposable SQLite copy migrated to `AddPersonalMatching`) was compared with `frontend/src/types/matching.ts`. The six matching routes, the `RunInfo`, `RunState`, `Recommendation`, `Dimension` and `RecommendationPage` schemas, and the `q`, `grade`, `minScore`, `mode`, `page` and `pageSize` query parameters all match. The API has no sort parameter.

## Screens and routing

- `/recommendations` (any signed-in user), linked from the main navigation as **Recommendations**, between Jobs and My jobs.
- **Matching status** panel, from `GET /matching/runs/latest`:
  - States: no run, queued, running (with "Cancellation requested" when it applies), completed, partly completed, failed, cancelled and interrupted.
  - Counts: eligible jobs, jobs scored, AI analyses reused and recommended. "Recommended" shows "When finished" until the run publishes. Counts are shown as "—" while queued; no progress percentage is invented.
  - **Generate matches** (no run yet) or **Refresh matches** (finished run), and **Cancel matching** while active. Matching only starts from these buttons, never automatically (not on page load, not after a Search Profile change).
- Filters: keyword search (sent on submit only, 200 characters maximum), match grade, minimum match score (50 / 65 / 80 / 90, plus any valid value from a direct link) and analysis type (AI-assisted, rule-based or both). **Clear filters** keeps the page size.
- Results: server total, rank number, page size (20 / 50) and pagination. There is no sort control: the order is the backend's ranking, and the page says so.
- Detail panel for the selected job (`?job=<id>`). On a desktop (≥ 1024 px) the list is on the left and the details on the right. On small screens there is one column, **Back to recommendations**, and the list scroll position is restored.
- The page URL holds `q`, `grade`, `minScore`, `mode`, `page`, `pageSize` and `job`. Defaults are omitted. Each value is read once and an invalid value is dropped, so the API never receives a duplicate, empty or unsupported key. Changing a filter returns to page 1. A page past the end offers a link to the last page; after a personal change empties the last page, the page moves there automatically.

## Run progress, cancellation and cooldown

- While the latest run is Queued or Running, `GET /matching/runs/{id}` is polled every 2.5 s. The next request is scheduled only after the previous one has finished, so requests never overlap.
- Polling stops at a terminal state, on unmount, on sign-out or session expiry (401), and on account change (the personal scope is keyed by user id). It pauses while the tab is hidden and resumes when it is visible. After three failed polls in a row it pauses with **Check again**. A 404 reloads the latest run.
- Leaving the page never cancels the run. On return, the latest run is loaded again.
- `POST …/cancel` returning 202 shows **Cancellation requested**, never "Cancelled". The status changes to Cancelled only when a later poll reports it. A 409 `Finished` says there was nothing to cancel and reloads the status.
- Admission problems use the backend's problem titles:
  - `ProfileRequired` links to the Search Profile.
  - `AlreadyActive` shows the run already in progress.
  - `Cooldown` shows when matching was last requested. The API returns no retry time, so none is shown.
  - `QueueFull` asks the user to try later.
- A request is never retried automatically, and the button is disabled while it runs, so a double click sends one POST. After a network failure the page reloads the latest run and says the request may or may not have been received.
- Run outcomes use safe wording for the coarse `errorSummary` codes (budget reached, provider unavailable, validation, network, timeout, restart). Provider messages, configuration, token counts and costs are never shown.

## Recommendation cards and details

- Cards show:
  - Title, company and location.
  - Employment type and work arrangement.
  - Salary from the existing formatter: missing salary reads "Salary not disclosed", never 0, and unreliable salary reads "needs checking".
  - Availability (Unverified jobs are labelled as not yet verified).
  - Score out of 100, grade, evidence coverage and analysis mode.
  - Saved and application badges, and the **Save** and **Ignore** buttons.
- Scores are rounded to whole numbers. Grades show their ranges (Excellent 90–100, Strong 80–89, Good 65–79, Partial 50–64, Low below 50). The page explains that a score is not a chance of an interview or an offer, and that coverage is not AI confidence. The ranking score is explained as the score adjusted for limited evidence.
- Score breakdown: all seven dimensions with their weights.
  - Known dimensions show the score with a meter (`role="meter"`, with value text), plus the rule and AI parts when present.
  - Unknown dimensions show "Insufficient evidence", with no meter and no zero.
  - NotApplicable dimensions show "No preference in your profile".
- Analysis section headed "AI-assisted analysis" or "Rule-based comparison". It contains the summary (skipped when it only repeats the heading) and these lists:
  - Skills evidenced by your profile.
  - Related skills (not confirmed proficiency).
  - Requirements not evidenced in your profile ("You may still have them").
  - Unclear requirements.
  - Strengths and concerns.
- The API does not say whether a skill is required or preferred, so the page does not either.
- All AI text, skill names and the job description render as plain text. There is no HTML rendering.
- The application link comes from `GET /jobs/{id}` (the backend-selected eligible URL) and opens in a new tab with `noopener noreferrer`. Opening it never changes JobPilot state. A job with no eligible link says so.
- A job that is no longer recommended (404 from `GET /recommendations/{id}`) shows an explanation with links to Job Explorer and My Jobs.

## Personal actions and freshness

- **Save / Saved**, **Ignore** and **Mark as applied** reuse the Phase 4 controls and API. A fixed, click-through message reports the result.
- After the server confirms, the list and the details reload. A saved job stays in the list; an ignored or applied job disappears because the backend excludes it. Nothing changes optimistically. **Mark as applied** is only sent from its own button, never from an Apply link.
- Results are read through the backend's freshness checks. When the latest run published results but none are current (Search Profile, listings or tracking changed, or they expired), the page says the earlier results are no longer current and offers **Refresh matches**. It does not start a run.
- Other empty states: no run yet; in progress; finished with no recommendations (with eligibility guidance and a Search Profile link); failed or cancelled; and no results for these filters.

## Privacy and request rules

- Every call goes through the existing API client: cookies, `X-XSRF-TOKEN` on POST, one retry after an anti-forgery failure, and the 401 handler. No `UserId` is sent. POST bodies are empty.
- Run and job identifiers are checked as UUIDs before a request is built.
- Responses for an older query, revision or account are ignored. Recommendations, Search Profile data and analysis text are never written to `localStorage`, `sessionStorage` or any shared cache.
- The browser never calls DeepSeek and has no AI configuration screen.

## Files

New:
- `pages/RecommendationsPage.tsx`, `types/matching.ts`, `services/matching.ts`.
- `matching/query.ts`, `format.ts`, `errors.ts`, `useMatchingRun.ts`.
- `matching/components/MatchBadges.tsx`, `RunPanel.tsx`, `RecommendationCard.tsx`, `RecommendationPanel.tsx`.
- `jobs/useIsDesktop.ts`.
- Tests: `pages/RecommendationsPage.test.tsx`, `matching/matching.test.ts`, `test/matchingFixtures.ts`.

Changed:
- `pages/App.tsx` (route) and `components/AppHeader.tsx` (navigation link).
- `jobs/components/JobDetailPanel.tsx`: `ApplySection` is exported, with no behaviour change.
- `myJobs/components/PersonalActions.tsx`: the inline message is skipped when the caller handles `onFeedback`. No existing caller is affected.
- Regression correction (see below): `myJobs/components/NotesEditor.tsx`, `myJobs/components/ApplicationSection.tsx`, and the keyword boxes in `pages/MyJobsPage.tsx` and `pages/RecommendationsPage.tsx`, plus four regression tests.

## Verification (2026-12-15)

- `npx tsc --noEmit` passed. `npm test`: 287 passed in 15 files (238 existing plus 49 new). `npm run build` succeeded (JS 522 kB, 153 kB gzip; Vite warns about the 500 kB chunk size). No lint script is configured. `git diff --check` passed, and the new files have no trailing whitespace. Backend: 528 passed, with no backend file changed.
- In 3 of 10 full-suite runs, one or two existing `MyJobsPage` tests failed; see the regression correction below, which resolved this.
- Browser check against the real API on a disposable copy of the development SQLite database:
  - Setup: migrated to `AddPersonalMatching`, with job and listing fingerprints identical before and after, and integrity checks clean. `Matching:Enabled=false` and the scheduler off. HTTPS proxy trusted through the exported public development certificate. Two temporary accounts.
  - Steps:
    1. No-run state, then `ProfileRequired` before a profile existed.
    2. Synthetic Search Profile.
    3. RuleOnly run seen as Queued, then Completed (21 eligible, 21 scored, 5 recommended), with one poll and no further requests.
    4. Scores, coverage, unknown dimensions and the Unverified warning.
    5. Grade, minimum score, mode and keyword filters, plus pagination with server totals.
    6. Save (job stays), Ignore and Mark as applied (each job leaves the list after confirmation), then My Jobs shows all three.
    7. Real `Cooldown`, with one POST from a double click.
    8. Leaving during a run (no cancel, finished on return).
    9. Reload and direct links.
    10. A second user sees none of the first user's runs or results, including by run id and job link.
    11. Changing the Search Profile shows the stale state without starting a run.
  - Layouts at 1440, 1024 and 390 px have no horizontal overflow, including the mobile details view.
  - Two issues found here were fixed: the "Matching requested" notice outlived the finished run, and the rule-based summary repeated its heading.
- Hybrid results were verified only with mocked API responses in the tests, built on the earlier live DeepSeek check from Phase 5B. No live DeepSeek request was sent in this phase, and Hybrid was not shown in the browser. Cancellation against the real API was not run, because the rule-based run finishes in about 2.5 s and the cooldown then blocks another; it is covered by mocked tests.
- The development database was not migrated or changed (its SHA-256 hashes match before and after). The disposable database, accounts, certificate export, launch configuration and servers were removed. No external job service, SerpApi, DeepSeek or Google Maps request was made.
- Not run: PostgreSQL.

## Regression correction: intermittent My Jobs failures (2026-12-15)

### Symptoms

Existing `MyJobsPage` tests failed intermittently in full-suite runs and always passed alone. The failures were reproduced and captured in two forms:

- **"guards dirty notes on … navigation and refresh"** (any of the four cases), failing at `MyJobsPage.test.tsx:350`. The test first saw "Notes saved.", but `beforeunload` was still blocked. Reproduced in 2 of 6 normal full runs, and in 1 of 10 runs with temporary instrumentation. The instrumented failure showed the textarea and Save button already gone, and the guard released one task later.
- **"offers and sends the … status"**, failing after about 1050 ms with `expected undefined to deeply equal { status: 'Declined' }`: the PATCH was never sent. Reproduced in 1 of 6 runs with two full suites running at the same time. Normal runs and runs alongside the backend tests did not reproduce it.

### Root cause

In both cases a value was updated in a React passive effect (`useEffect`), which runs on a later task than the DOM commit. In Node, React's scheduler flushes those effects with `setImmediate`. Testing Library resumes after `findBy*` with a `setTimeout(0)`, and the order of the two depends on load. A test, or an equally fast user, could therefore act between the commit and the effect:

1. `NotesEditor` removed the `beforeunload` listener, and reported the dirty state to the page, in passive effects. For a moment, "Notes saved." was shown while reloading would still warn.
2. `ApplicationSection` copied the server status into the editable draft in a passive effect that also ran on mount. A status chosen before that effect ran was overwritten back to the current status, so **Update status** stayed disabled and nothing was sent. This was a genuine application race, not only a test problem.

The same overwrite pattern existed in the My Jobs keyword box and in the new Recommendations keyword box.

The matching tests did not cause this: they run in a separate file and environment. The `PersonalActions` change is not used by `NotesEditor` or `ApplicationSection`. More test files did add CPU load, which made the timing gap more likely to show.

### Correction

- `NotesEditor`: the dirty report and the `beforeunload` listener use `useLayoutEffect`, so the guards change in the same commit as the editor.
- `ApplicationSection` and both keyword boxes: the value follows its source by adjusting state during render, and only when the source actually changes. Nothing overwrites the user's input after mount.

No timeouts, delays, retries, parallelism settings or assertions were changed, and no test was removed.

### Regression tests

Four new tests act inside a `MutationObserver` callback, which runs right after React commits and before scheduled effects:
- The notes guard is released when "Notes saved." appears.
- A status chosen as soon as the record appears is kept and sent.
- A keyword typed as soon as the search box appears is kept and submitted, on My Jobs and on Recommendations.

With the old code restored temporarily, all four failed every time (the notes and status tests 5 of 5). With the fix they pass.

### Results

- My Jobs alone: 5 runs of 39 and 3 runs of 40, all passing.
- Normal full suite: 8 consecutive runs, each 291 passed (287 existing plus 4 regression tests), with no failures.
- Two full suites at once: 8 of 8 suites passed, 291 each.
- `npx tsc --noEmit` and `npm run build` succeeded. `git diff --check` passed, and the changed files have no trailing whitespace.

### Limitations

The fix covers the confirmed pattern in the four places above. `SearchProfilePage` and the Admin invitation dialog also register `beforeunload` in passive effects. Their tests have not failed and they were not changed. The two effects that only clear a message (`setAnnouncement(null)`) were left as they are.
