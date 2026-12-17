# Phase 8C — Daily Digest Frontend

Status: implemented and covered by offline tests. Also checked in a real browser against the actual API on a migrated disposable SQLite copy, with the scheduler, matching, maps and research disabled and with fixture editions (see Verification). Backend business logic, migrations and the development database are unchanged.

The frontend follows the [Phase 8 contract](phase-8-daily-digest-contract.md) and the Phase 8B records in `backend/JobPilot.Application/Digests/Digest.cs` and `Matching/MatchingPolicy.cs` (Assessment, Dimension, Analysis). It adds no endpoints, fields or status values. Runtime OpenAPI on the disposable API listed `settings` (GET, PUT), `today`, `history` and `{digestId}` (GET), plus `POST /commute/runs`.

## Routes and navigation

- **Route:** `/daily-digest` is a protected route inside `RequireAuth` and `PersonalJobsScope`, so it remounts on sign-out and account change.
- **Default destination:** `resolveRedirectTarget` returns `DEFAULT_SIGNED_IN_PATH` (`/daily-digest`) when there is no valid protected return destination. Deep links such as `/my-jobs` are still restored after sign-in.
- **Root and unknown paths:** `/` redirects to `/daily-digest`, and unknown paths reach it through `/`.
  - The Phase 2 placeholder `HomePage.tsx` is no longer routed. Its Search Profile status card now sits on the Digest page, and the file is left in place.
- **Navigation:** Daily Digest, Job Explorer, Recommendations, My Jobs, then Search profile and (Admins only) Admin. Commute settings and Sign out are unchanged. The same wrapping header serves desktop and 390 px.
- **URL state:** `?digest=<id>&view=all&job=<id>&history=<n>` holds the edition, view, selected job and history page, so reload, Back and Forward work.
  - Malformed Digest IDs are ignored without a request.
  - Nothing is put in storage.

## Page structure (`pages/DailyDigestPage.tsx`, `src/digest/`)

- **Header:**
  - Title.
  - Malaysia-local date of the edition shown, with the publication time in Malaysia time when one exists.
  - Short intro linking the Search Profile.
  - Settings card with an on/off switch. The fixed schedule ("Weekdays · 08:00 Malaysia time · up to 20 jobs") is information only; there is no editable time, zone, count or weekend option.
- **Summary:** the server's own `jobCount`, `newJobCount`, `additionalCount`, `reviewed` and `remaining`, plus a plain `role="progressbar"` of reviewed jobs. No charts and no client-side counting.
- **Split view:** ranked list left and detail right on large screens. On mobile the list and the detail are separate views; the original list scroll position is restored on return.
- **History:** "Previous Digests" from `GET /history?page&pageSize=10`, showing date and counts. Server pagination; an edition is fetched only when it is opened.
- **Status panels (`DigestStatusPanel`)**, one per contract status. Only Preparing says that work is running; none shows a countdown or percentage.
  - **Disabled:** onboarding with a "Turn on Daily Digest" button. It explains up to 20 jobs, the Search Profile, weekdays, 08:00 Malaysia time, avoiding Digest repeats from the last 30 days, and that commutes are never automatic.
  - **ProfileRequired:** links to the Search Profile. The link carries history state, so the Search Profile page shows "Back to Daily Digest" to the same address.
  - **SchedulerDisabled:** explains that scheduled preparation is switched off for this server.
  - **WaitingForSchedule:** not prepared yet, with the fixed schedule.
  - **Preparing:** being prepared; the page checks again automatically.
  - **Failed:** not prepared and not retried from the page.
  - **Weekend:** not a failure.
  - **MissedWindow:** none today.
  - **Empty:** a published edition with no jobs is shown as a normal result, not an error.

## Settings

- `PUT /settings` with exactly `{ enabled }` and CSRF.
- A ref plus a disabled button prevent duplicate submissions. On success `today` is re-read, and a failed save leaves the setting unchanged.
- Turning the Digest off keeps the published edition and history; the card shows "Off. Previous Digests stay available."

## Polling (`useDigestToday`)

- `GET /today` uses a server-directed one-shot timer for WaitingForSchedule when nextCheckSeconds is present. Regular polling runs while the status is Preparing: every 10 s, chained after each response, never overlapping. "Try again" during an open request queues one follow-up instead of sending a second request.
- **Pausing:** polling pauses while the document is hidden and resumes on `visibilitychange`. It stops after three failures and resumes on "Try again".
- **Stale responses:** a token ignores responses from an earlier key or an unmounted page (sign-out and account change remount the page).
- **Never polled:** SchedulerDisabled, Failed, Disabled, Weekend, MissedWindow, Ready and Empty.
- **No generation from the browser:** the frontend never starts generation, matching or settings retries.

## Review workflow

- **To review (default):** entries with `reviewed=false`, in original rank order. Saved jobs stay here.
- **All jobs:** every entry with its original rank, snapshot score, grade, coverage and selection reason ("Newly discovered" / "Additional pick"). Current availability and tracking are shown separately.
- **After Ignore or Mark as applied:**
  - The personal-jobs version changes, so the Digest and the job detail are re-read.
  - Progress updates, and the item leaves To review but stays in All jobs.
  - The next visible job is selected (or the previous one at the end).
- **Returning to review:** Restore, or correcting an application to NotApplied, brings the job back to To review on the next read, because the server computes `reviewed`.
- **Personal actions:** the existing Phase 4 `PersonalActions` (save, ignore, mark as applied). Notes and the full record link to My Jobs, where the unsaved-notes guard applies. Opening an Apply link never marks a job applied.

## Detail (`DigestJobPanel`)

- **Current data:** the listing, description, availability and application link come from `GET /api/v1/jobs/{jobId}` now; no stored URL is used.
- **Closed listings:** only `Closed` and `Expired` count as closed. Such a job keeps its rank and item, the apply link is hidden, and a note explains why. Unknown, stale and unverified listings are not called closed; the server decides whether a link is offered.
- **Historical snapshot:** "Match details when this Digest was published" reuses the existing Recommendations sections (`MatchSummary`, `Breakdown`, `Analysis`) through a shared `MatchView` type.
  - Shows dimensions, evidenced, related and unevidenced skills, unclear requirements, strengths and concerns.
  - A null score or grade is shown as missing, never computed. The score is described as not a chance of an interview.
- **Commute and company:** commute information and the company link are included. Source text is rendered as plain text.

## Commute

- `CommuteRunInput` gains `{ mode: 'Digest'; digestId; jobId? }`. The batch panel ("Calculate commutes") sends `{ mode: "Digest", digestId }`; the detail's single-job button sends `{ mode: "Digest", digestId, jobId }`.
- **Reuse:** `CommuteScope` shows a one-job Digest run as a single-job calculation. `CommuteRunPanel` accepts a `request`, description and results hint, and defaults to Recommendations.
- **Nothing automatic:** there is no automatic Google request, and the map SDK is not loaded on the Digest page. Route preview, flags, quotas and cleanup are unchanged.
- **Transient results:** results are cleared by the existing scope on sign-out, account change, commute settings change and invalidation.
- **No reordering:** rankings never change because of commutes. Without an origin, the panel links to Commute settings.
- **Shared error text:** the 409 "No eligible jobs" message is now worded for any list.

## Company

- **Link:** the shared `CompanyLink` is used, and nothing is requested per card. The company page accepts `/daily-digest` as a return destination ("Back to Daily Digest"), restoring the edition, view, selected job and scroll position.
- **No automatic research:** the Digest never starts company research.

## Responsive, accessibility and privacy

- **Widths:** checked at 1440, 1024 and 390 px with no horizontal overflow.
- **Focus and semantics:** the detail heading takes focus. Cards are labelled links, the view switch is a labelled group of `aria-pressed` buttons, and the progress bar has a value text. The bar's width transition is motion-safe only.
- **Privacy:**
  - Nothing is written to local or session storage, and late responses after unmount are ignored.
  - Tests stub the maps key and route-preview flag, so they do not depend on `.env.local`. `.env.local` was not modified.

## Contract observations (backend unchanged)

- **No time information:** `DigestToday` has no next-eligible time, run start time or preparation progress, so the page states only the fixed schedule and never estimates a time.
- **Preparing is unreachable while scheduling is off:** with `SchedulerEnabled=false` the server reports SchedulerDisabled before any run state. Phase 8D subsequently verified active generation with the isolated scheduler enabled. Explicit logout no longer passes private return URLs to the next sign-in.
- **No commute state on Digest items:** Digest items (Explorer `JobSummary`) carry no `commute` state. Cards show only this page's own results; the detail uses the commute state from `GET /jobs/{id}`.
- **Unset availability:** a job whose row was set to Closed on the copy was still reported as `Unknown` availability, because availability follows the listings.
- **Company ids:** in the Phase 7 data, company ids equal the id of a job they were created from. Links work; this is noted only to avoid confusion.

## Verification

| Check | Result |
|---|---|
| Baseline (start) | Frontend 445 passed; `tsc --noEmit` passed. |
| Closeout suite | 492 passed in three consecutive runs (47 new Daily Digest tests, plus updated routing and navigation expectations in existing tests). |
| Intermittent pre-existing tests | `CompanyIntelligence.test.tsx` focus and Back tests failed 3 times in 12 full runs under parallel load (none in the final three) and passed in isolation; Phase 8C does not touch them. |
| Mutation checks | Polling a non-Preparing status, removing rank ordering, removing next-job selection and removing the overlap guard each fail a test. The duplicate-PUT ref is defence in depth: the button is already disabled between clicks. |
| `tsc`, `npm run build`, `npm audit` | Pass; 0 vulnerabilities. The existing >500 kB main-chunk warning remains. |
| `git diff --check` | Pass. No lint script is configured. |
| Browser (real API, disposable copy) | Sign-in default to `/daily-digest`; ranks, reasons and counts; Ignore → next job, progress, All jobs; Restore → back to review; Back and Forward; history pages 1–2 and a previous edition with indicator, scroll to top and Back to today; detail snapshot vs current; company link and return; mobile list and detail with scroll restore; 1024 and 390 px without overflow; newcomer onboarding → Turn on (one PUT) → ProfileRequired → Search Profile and back → SchedulerDisabled → off → onboarding; sign-out clears the page; no commute POST, route preview or research request was sent. |
| Fixes from the browser pass | Unknown availability was wrongly called closed; the apply-link note appeared without a link; opening an edition from the bottom kept the scroll position; the company page dropped the Digest return. Each has a test. |
| Database isolation | Development SQLite SHA-256 `202AA1D4…61B6` and SHM hash unchanged before and after, empty WAL, integrity ok, still on `20261216160835_AddCompanyIntelligence`. Only the disposable copy moved from 13 to 14 migrations. The API was started with `Database__Provider`, `ConnectionStrings__Default` and `JOBPILOT_EXPECTED_DISPOSABLE_DB` in its process environment; the startup guard and `PRAGMA database_list` confirmed the copy. Synthetic users and fixture editions were used, and the copy, scripts, certificate export and launch configuration were removed afterwards. |
