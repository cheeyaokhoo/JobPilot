# Phase 6C — Commute Intelligence Frontend

Status: implemented on 2026-12-16. All 354 frontend tests passed (61 of them new), as did the type check and the production build. Checked in the browser against the real API, on a disposable SQLite copy with Google Maps disabled. Route preview is built but switched off because the backend has no route-geometry contract. No live Google Maps, DeepSeek or discovery requests were made.

The backend contract is [phase-6-commute-intelligence-contract.md](phase-6-commute-intelligence-contract.md). This frontend uses only the endpoints, fields, enum values and problem titles defined there. No backend source, migration or contract was changed.

## 1. Endpoints used

| Use | Request | Where |
|---|---|---|
| Load settings | `GET /api/v1/commute/settings` (404 = none) | Commute settings page; Recommendations panel; before each calculation |
| Save settings | `PUT /api/v1/commute/settings` with all five fields | Commute settings page |
| Delete settings | `DELETE /api/v1/commute/settings` | Commute settings page, after confirmation |
| Validate the saved location | `POST /api/v1/commute/settings/validate` | Commute settings page, button only |
| Calculate | `POST /api/v1/commute/runs` with `{mode:'Single', jobId}` or `{mode:'Recommendations'}` | Detail panels; Recommendations panel |
| Progress | `GET /api/v1/commute/runs/latest`, `GET /api/v1/commute/runs/{id}` | During and after a calculation |
| Cancel | `POST /api/v1/commute/runs/{id}/cancel` | Progress block |
| Job state | `GET /api/v1/commute/jobs/{id}` | My Jobs details only |
| Job state, embedded | `commute` on `JobDetail` and `Recommendation` | Explorer, Recommendations cards and details |

Types are in `frontend/src/types/commute.ts` and the client is in `frontend/src/services/commute.ts`. Path ids must look like GUIDs. The browser never sends a user id; the backend resolves the owner from the cookie session.

## 2. Screens

- **Commute settings (`/commute-settings`)**, reached from the header's user area:
  - Controls: an on/off switch; Residential address or Nearby public landmark (the field is labelled Address or Landmark, with an example); Driving as fixed text; Morning departure time (default 08:00, Malaysia time UTC+8).
  - Validation runs only after the settings are saved, enabled and unchanged. Changing the location or its type clears the result; changing only the time keeps it. The result exists only in the page.
  - Delete asks for confirmation. Save and Discard sit in the footer.
  - Unsaved changes are guarded both when leaving inside the app and when reloading or closing the tab.
  - A privacy section explains that the location is stored encrypted, is sent to Google Maps only on validation or calculation, and that estimates are temporary.
- **Recommendations:**
  - A "Commute estimates" panel, separate from matching, with the summary line "Morning commute · Driving · 7:45 AM" built from the saved time.
  - "Calculate commutes" asks the server for its first 20 current recommendations in ranking order; filters do not change which jobs are used.
  - Cards show one neutral line, e.g. "Driving · 28 min · 14.2 km · Google Maps", or a short state such as "Workplace area only".
  - Commute never changes ranking, sorting or filtering.
- **Shared `CommuteInformation`** in the Recommendations, Job Explorer and My Jobs details:
  - Shows duration, distance, departure in Malaysia time, a note that traffic is predicted, workplace precision, "Estimate from Google Maps" and the temporary-result note.
  - "Calculate commute" or "Recalculate commute" is offered only for Active or Candidate jobs. My Jobs offers single-job calculation only.
- The starting location is shown only on the settings page. Detail panels say "Starting location → Workplace".

## 3. Transient result lifecycle

- Estimates come **only** from the initiating `POST /runs` response. A `GET` is never treated as an estimate, and `Available` is accepted only from the POST, with positive seconds and meters.
- Results are kept in a page-scoped React context (`CommuteScope`). There is no global store and nothing is written to localStorage, sessionStorage, IndexedDB, cookies, URLs, caches, analytics or logs. In the browser check, storage, cookies, IndexedDB, Cache Storage and service workers were all empty, and the URL never contained the location.
- Results are cleared when:
  - the page is left or reloaded (the scope unmounts);
  - the user changes (`PersonalJobsScope` is keyed by user id, so logout or switching account remounts the page);
  - the settings version changes, settings are disabled or deleted. This is re-checked when the tab becomes visible and before each calculation;
  - a newer calculation starts.
- Late responses are ignored with a token counter. The POST is aborted when the page unmounts or the results are cleared. That only stops waiting; the server run continues and keeps its own lifecycle.

## 4. Progress, cancellation and failures

- **Progress polling:**
  - While the POST is open, progress is read every 2 s in sequence, never overlapping, and is skipped while the tab is hidden.
  - The latest run id seen before the POST is remembered, so an older run is not mistaken for the new one.
  - Progress shows the real status and "X of Y workplaces checked".
- **Cancel** is enabled once the run id is known and shows "Requesting cancellation…" then "Cancellation requested". A cancelled POST returns `items: []`, and the panel says that no estimates were produced.
- **Duplicate prevention:** buttons are disabled while a calculation is running, and a 409 "Busy or settings changed" is shown in plain English.
- **Partial results:** a Partial run shows the estimates it delivered plus a summary of the other states.
- **Connection lost:**
  - If the POST fails on the network, the panel says the connection was lost and keeps polling the run.
  - It stops after 3 failed or 3 unadmitted checks, then offers "Check again".
  - It never retries the POST: the results of a lost POST cannot be recovered.
- **Interrupted:** on mount the Recommendations panel reads the latest run. An `Interrupted` or recently finished run is described without estimates.
- **Not implemented:** a client timeout, automatic retry, or automatic cancellation when leaving the page.

## 5. Messages

`frontend/src/commute/format.ts` maps every backend value to plain English, and unknown values fall back to neutral text.

- **Covered values:**
  - Job states: NotCalculated, Pending, Available, Remote, AreaOnly, Unconfirmed, OriginRequired, BudgetExceeded, Unavailable, Stale.
  - Precision: Exact, Probable, AreaOnly, Remote, Unknown.
  - Run statuses: Queued, Running, Succeeded, Partial, Failed, Cancelled, Interrupted.
  - Validation results: Valid, Unconfirmed, BudgetExceeded, Unavailable.
  - All ten reason codes. Reasons are deduplicated, and unknown codes are dropped.
- **Problem responses:**
  - 409 OriginRequired, 409 No eligible jobs and 409 Busy or settings changed.
  - 503 Commute unavailable, 400 validation errors, 401 and network failures. These are classified in `commute/errors.ts`.
- Example from the browser check: "There are no eligible jobs to calculate. Only open or unverified jobs, and your current recommendations, can be calculated."

## 6. Route preview (built, disabled)

> Superseded by [Phase 6D](phase-6d-route-preview-frontend.md): the backend now provides the route-preview endpoint and the frontend uses it when configured. The text below records the Phase 6C state.

- **Dependency:** the backend contract has no route geometry. The application therefore uses `unavailableRouteProvider`: "View commute route" is disabled with "Route maps are not available yet." No endpoint was invented.
- **Proposal:** a future approval might add something like `POST /api/v1/commute/jobs/{jobId}/route-preview`, returning an encoded polyline from the same initiating response and never stored. This is a **proposal only, not part of the contract**.
- **Modal:** large; about 70% map and 30% details on desktop, full-screen and stacked on mobile.
  - The geometry is requested once, only when the modal is opened.
  - The map renderer is a separate lazy chunk.
- **Animation:**
  1. Fit the bounds.
  2. Show the start and end markers.
  3. After 250 ms, draw the line from the start along the decoded path over 2 s, eased, with a moving front.
  4. Draw the full route and highlight the details.
  - Replay reuses the loaded geometry and the same map.
  - Reduced motion shows the full route at once.
  - Closing cancels frames and removes overlays, then focus returns to the button.
- **Failures:** malformed or missing geometry, a failed request and a map that cannot load each show a message, and the commute details stay visible.
- **Renderers:**
  - `GoogleRouteMap` uses the Maps JavaScript API. It loads only when `VITE_GOOGLE_MAPS_BROWSER_KEY` is set. That must be a separate, browser-restricted key, never the backend `GoogleMaps:ApiKey`.
  - With no key the loader rejects without adding a script tag. Google attribution is left to the Maps renderer.
  - No key exists, and **no live map was loaded**: this renderer is tested only with a fake `google.maps`.
  - `SyntheticRouteMap` is an SVG renderer for fixtures. It is labelled "Synthetic demonstration · not a real map or route", is never used with Google geometry, and is not wired into the application.
- **Demo page:** `/dev/route-preview-demo` is a development-only page using synthetic data. It is omitted from production builds (`import.meta.env.DEV`). A search of the build output found no demo page and no synthetic route data. The SVG renderer and its warning label remain as a lazy chunk, which loads only for a synthetic provider; the application never uses one.

## 7. Verification

| Check | Result |
|---|---|
| `npx tsc --noEmit` | Passed |
| `npx vitest run` from `frontend/`, five consecutive runs | 354/354 passed each time (293 earlier tests + 61 new) |
| `npm run build` | Passed. Entry JS is 506.30 kB, up from 486.73 kB; route preview, maps and the settings page are separate chunks |
| `npm audit` | 0 vulnerabilities |
| `git diff --check` and a trailing-space scan of new files | Clean |
| Browser, on a disposable SQLite copy with Google Maps disabled | See below |

New test files:
- `commute/commute.test.ts` (12)
- `pages/CommuteSettingsPage.test.tsx` (13)
- `pages/CommuteIntegration.test.tsx` (25, covering Recommendations, Explorer and My Jobs)
- `commute/preview/RoutePreview.test.tsx` (11)

The existing Recommendations and My Jobs tests needed the new commute requests declared in their fetch mocks. No assertion changed.

**Browser check:**
- **Setup:**
  - The copy was migrated with only `AddCommuteIntelligence`.
  - Google Maps, matching and the scheduler were turned off on the command line.
  - The Vite proxy trusted the exported dev certificate, so TLS validation stayed on.
- **Results:**
  - Saving a landmark at 07:45 worked.
  - Validation returned Unavailable with "The location service was unavailable."
  - The Recommendations summary showed 7:45 AM.
  - Calculating with no recommendations returned the 409 message.
  - A single Explorer job returned AreaOnly from the server.
  - My Jobs calculated a single job.
  - After reload no estimate remained, and only the server's own state was shown.
  - Delete worked, and Recommendations then asked for a starting location.
- **Layout:** no horizontal overflow at 390, 1024 or 1440 px. The synthetic demo was captured mid-animation and complete at 1440 and 390 px.
- **Traffic and storage:** only `localhost` was contacted, and browser storage stayed empty.
- **Data safety:** the development database hashes were unchanged, and all temporary files, users and servers were removed.

**Not verified:**
- a real `Available` estimate in the browser (covered by tests with fixtures only);
- live Google Maps JavaScript;
- the account-switch flow in the browser (covered by tests);
- PostgreSQL.

## 8. Phase 6D requirements

1. Approve and implement a route-geometry contract, or keep route preview disabled.
2. Decide on a browser-restricted Maps JavaScript key and approve a live map load.
3. With live approval, verify a real `Available` estimate end to end, including partial batches, cancellation during a live run and attribution.
4. Apply `AddCommuteIntelligence` to the development database only with separate approval.
5. Verify PostgreSQL before deployment.
