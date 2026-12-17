# Phase 7C — Company Intelligence Frontend

## Phase 7D integration update

The header now describes deterministic association or unresolved employer identity without inferring legal registration. ResearchPanel explains service configuration, identity or source permission limitations when starting is unavailable. Legacy payloads keep the neutral fallback. Prior reports remain visible. See the [updated contract](phase-7-company-intelligence-contract.md) and [acceptance evidence](../development/phase-7-acceptance.md) for the running mock transport, two-account polling and both additional job entry points.

## Historical Phase 7C results

Status: implemented, covered by offline tests, and checked in a real browser against the actual API on a migrated disposable SQLite copy with research disabled and fixture reports (see Verification). No live DeepSeek research was run. The backend and the development database are unchanged.

The frontend follows the [Phase 7 contract](phase-7-company-intelligence-contract.md) and the Phase 7B records in `backend/JobPilot.Application/Companies/Research.cs`. It adds no endpoints, fields or enum values.

## Route and entry points

- **Route:** `/companies/:companyId` is a lazy, protected route inside `RequireAuth` and `PersonalJobsScope`.
  - Non-GUID IDs show "Company not found" without sending a request. A 404 shows the same page.
  - There is no Companies directory and no sidebar entry.
- **Entry points:** the job detail panels in Job Explorer (`JobDetailPanel`), Recommendations (`RecommendationPanel`) and My Jobs (`PersonalJobPanel`). They use the shared `CompanyLink`.
  - The company name becomes a link, and "View company intelligence" appears below it, only when `job.companyId` is a valid GUID. Otherwise the employer name stays plain text.
  - IDs are never inferred from names.
  - `companyReportAt` adds "· report available". No company request is made from lists or details.
- **Return:**
  - The link stores `{pathname, search, label}` in history state, so the URL stays clean.
  - Back on the company page uses `navigate(-1)`. This keeps the job page's filters, pagination and selection, which already live in its URL.
  - Scroll position is held in memory per history key and restored when the list renders (`useCompanyReturnScroll`).
  - A direct visit, or a new tab, falls back to "Back to jobs" (`/jobs`).
  - Paging related jobs replaces the history entry and keeps the return state.

## Page structure

1. **Header.** Shows the initials fallback (no logo fetching), the name, a status badge and a note that the research is shared and limited to permitted sources. No legal name, industry, website or country is shown because `CompanyView` has none.
2. **Research panel.** Shows report availability (`status`) separately from run state (`latestRun`), plus the controls.
3. **Report sections,** in order:
   - Company overview (`Overview`).
   - Employee experience: `EmployeeExperience`, `Management`, `WorkLife`, `Benefits`, `Development` and `Security` as sub-themes.
   - Positive feedback (`PositiveFeedback`, green accent).
   - Employee concerns (`Concerns`, amber accent).
   - Interview experience (`Interview`, candidate opinions only).
   - Business, technology and recent news (`News`, `Technology`).
   - Workplace information (`Workplace`).
   - Other findings (unknown topics).

   Empty sections are omitted. When the report has claims but none are employee or candidate opinions, a neutral "No employee feedback / No interview experiences are available from permitted research sources" line appears.
4. **Sources and research limitations.** A numbered source list followed by `report.limitations`.
5. **Open jobs at the company.** `GET /jobs?page&pageSize=10`, with server pagination. The page number is in `?jobsPage=` and the section is visually secondary.

## Claims and evidence

- **Kind labels:**

  | Backend kind | Label |
  |---|---|
  | `VerifiedFact` | Verified fact |
  | `ReportedClaim` | Reported |
  | `EmployeeOpinion` | Employee opinion |
  | `CandidateOpinion` | Interview candidate opinion |
  | `AIInterpretation` | AI interpretation |

  An unknown kind shows **Unclassified**; it is never upgraded. A tooltip explains each kind, and the label text means meaning never depends on color alone.
- **Opinions:** sections that contain opinions state that they are individual views, not facts about the company. Opinions are never merged, counted or scored. There are no ratings, gauges, meters or sentiment scores.
- **References:**
  - `claim.evidenceId` joins to `sources[].id`, and the reference number is the source's 1-based position in the order the backend returns.
  - `[n]` is a keyboard-focusable link. Activating it moves focus to the source entry (`tabIndex=-1`) and highlights it.
  - A missing source shows "(source not available)".
  - The supporting `quote` is shown as an excerpt when it differs from the claim text.
- **Source entries** show the title, domain, category, method (Search → "Search result summary", Fetch → "Retrieved page"), publication date if any, observed time (Malaysia time; SQLite values without `Z` are read as UTC) and the excerpt.
- **External links:**
  - Only `https:` URLs without credentials become links, opened with `target="_blank" rel="noopener noreferrer nofollow"`.
  - Other schemes (`http:`, `javascript:`, `data:`, relative, malformed) are shown as text with "No safe link is available for this source."

## Research controls and lifecycle (`useCompanyResearch`)

- **Loading:** mounting or changing company performs one `GET /companies/{id}`. Research never starts on mount, effects, navigation, refresh, polling, focus, visibility changes or opening job details.
- **Starting:**
  - "Research company" (no report) or "Refresh research" (stale report) sends `POST /research/runs` with CSRF and no body.
  - The button is shown only when no run is active and the report is not current.
  - A synchronous in-flight guard and a disabled button prevent duplicate POSTs.
  - The button is disabled during the cooldown (`retryAt` in the future) and when `enabled` is false.
  - There is no force option.
- **Start responses:**
  - **202 with a Running run:** the page observes that run.
  - **200 with a non-running run:** "The current report is still up to date…", then the view reloads.
  - **429 `Capacity`:** a busy notice. Nothing is retried.
  - **429 `Cooldown`:** a notice, then the view reloads to show `retryAt`.
  - **409 `ResearchDisabled`:** an unavailable notice, then the view reloads.
  - **404:** not found.
  - **401:** the session ends and the global handler returns to Sign in.
  - **Network error:** "may or may not have started". The view reloads and nothing is resent.
- **Polling:**
  - Only while the run is `Running`, every 3 s, using `setTimeout` chained after each response, so polls never overlap.
  - Paused while the tab is hidden and resumed on `visibilitychange`.
  - After 3 consecutive failures polling stops and "Check again" appears; it only reloads the view.
  - A 404 on the run reloads the view.
  - On a terminal state polling stops, a polite announcement is made, and the view reloads so the new report and status come from the server.
- **Stale responses:** a token is bumped on company change and on unmount, and stale responses are ignored. Leaving the page stops observing but never cancels the run.
- **Shared runs:** a run already Running on load is observed without a POST. The panel shows real counts ("N searches · N page retrievals · N analyses"), never a percentage, and notes that leaving does not stop it. The initiator is never shown.
- **Cancel:**
  - "Cancel research" appears only when `canCancel` is true. It sends `POST /research/runs/{runId}/cancel` with CSRF and no body.
  - A 409 `Inactive` shows "already finished"; a 404 shows "only the person who started it".
- **Keeping the report:** during a refresh, after a failed refresh and after cancellation, the previous report stays visible with a note saying so.
- **Status wording:**
  - **LimitedInformation:** "Permitted public sources had too little information… This says nothing about the employer."
  - **Stale:** shows the dates.
  - **Failed:** gives the reason in plain words (Interrupted, Timeout, ProviderFailure, InvalidResponse).
  - **Disabled:** "Company research is currently unavailable for this company"; the report and related jobs stay visible. When a cooldown also applies, both lines are shown, so the cooldown date is not read as the moment research becomes available.

## Security

- The tab title names the company only while the page is shown; unmounting (leaving or signing out) restores the previous title.
- All research text renders as React text. There is no `dangerouslySetInnerHTML` and no provider HTML. Excerpts are never interpreted.
- No credentials, raw payloads, token counts, costs, initiator IDs, commute data or private records are displayed or requested.
- **Logout and account switch:** `PersonalJobsScope` is keyed by user, so the page remounts. The hook's cleanup drops pending responses and timers, and nothing is stored in browser storage.
- **Test configuration:** `src/test/setup.ts` stubs `VITE_GOOGLE_MAPS_BROWSER_KEY` and `VITE_COMMUTE_ROUTE_PREVIEW_ENABLED` to empty before each test. A developer `.env.local` therefore cannot change test results; before this, two Phase 6D tests failed with one present.

## Contract observations (backend unchanged; for backend review)

1. `CompanyView` has no legal entity name, industry, official website, country or identity-confidence field, so the header cannot distinguish an uncertain identity from missing research.
   - `enabled: false` covers the global switch, credentials, approved sources and an ineligible (`job:`) identity alike. The frontend therefore uses one neutral "currently unavailable for this company" message.
   - A separate reason field would be needed to explain which one applies.
2. The documented 200 response covers both a fresh report and an already Running run. The frontend distinguishes them by `state`.
3. `JobItem.companyId` and `companyReportAt` are typed as optional in the frontend, because the Phase 6 development database and older fixtures omit them.
4. Trading-name employers that do not end in Bhd/Berhad (for example "Alice F&B Sdn. Bhd. (Sushi Kazoku)") get a separate `job:` company per job, as designed. Those jobs never share a company page or related-jobs list, and their research is never enabled.

## Verification

| Check | Result |
|---|---|
| Baseline before changes | 397 tests, 395 passed: 2 failed only because a local `frontend/.env.local` had a browser key. Fixed by isolating the test env (above), after which the 66 commute tests passed. |
| Targeted tests | `src/company/CompanyIntelligence.test.tsx` (44 tests), plus 2 Recommendations and 1 My Jobs link tests. |
| Mutation checks | Removing the start in-flight guard, the unmount cleanup or the stale-response token each made a test fail. The two defects found in the browser (title kept after sign-out; cooldown hiding the disabled message) each got a regression test, and the title test was checked red, then green. |
| Full frontend suite | **444 passed** (21 files), rerun after the browser fixes. |
| `tsc --noEmit`, `npm run build` | Pass. The existing >500 kB main-chunk warning remains; `CompanyPage` is a separate 28 kB lazy chunk. |
| `npm audit` | 0 vulnerabilities. |
| Lint | Not configured. |
| `git diff --check` | Pass. |
| Backend suite | Not rerun: no backend source changed. |
| Real browser (actual API, migrated disposable SQLite copy, research disabled) | **Pass.** Fixtures: four real employers in the copy only were renamed "Fixture Alpha/Beta/Gamma/Delta Sdn Bhd" and given seeded reports with `.example` sources, and 6 open jobs were relinked to Gamma for pagination. Verified: signed-out redirect with no company request. Full report with all claim kinds, sections, opinion notes and limitations. Live response keys match the frontend types. Hostile text and `javascript:`/`http:` sources render as text, with no injected elements and only https links (`noopener noreferrer nofollow`). Limited information, failed run with cooldown, and stale report with a failed refresh. Related-jobs pagination (13 jobs, page 2, `?jobsPage=2`). Job Explorer → company link → Back restores the search, selection and scroll (112.8 px), and Forward plus refresh keep the return link. Focus starts on the company heading, and Tab then Enter on `[1]` focuses and highlights the source. No horizontal overflow at 1440, 1024 or 390 px. Sign-out clears the page and storage and, after the fix, the tab title. No research POST was sent. Research controls during a live run were not exercised (research disabled); they are covered by tests. Recommendations and My Jobs entry points are covered by tests only. |
| Live DeepSeek | Not run. Research stayed disabled. |
| Development database | Unchanged (SHA-256 identical before and after). The first API start ignored a command-line connection-string override (the launcher split the value at its space) and opened the development database for about 3 minutes. Its startup recovery UPDATEs (CommuteRuns, MatchingRuns) matched no rows and one failed sign-in found no user. It was stopped; the file hash is identical and the WAL stayed empty. The API was then restarted with environment-variable overrides and confirmed to use the copy. Use environment variables for future disposable runs. |
