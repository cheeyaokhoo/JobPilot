# Phase 6D — Frontend route preview integration

Status: implemented and verified offline on 2026-12-16. 396 frontend tests passed in five consecutive runs (354 earlier + 42 new), and the type check, production build and `npm audit` (0 vulnerabilities) passed. No live Google Maps load, route request or browser session against a preview-enabled backend was run.

This builds on [phase-6c-commute-intelligence-frontend.md](phase-6c-commute-intelligence-frontend.md). The backend contract is the [single-job route preview](phase-6-commute-intelligence-contract.md#single-job-route-preview) section. No backend file was changed.

## 1. Contract used

`POST /api/v1/commute/jobs/{id}/route-preview` (see `frontend/src/services/commute.ts`, `previewCommuteRoute`):
- No body, no query and no `Content-Type`. The request carries the cookie session and `X-XSRF-TOKEN` from the shared API client.
- The browser never sends coordinates, a user id or the origin.
- The id must be a GUID before any request is made.

`readPreviewCompletion` in `frontend/src/commute/preview/apiRouteProvider.ts` reads the 200 Completion envelope:

| Response | Result |
|---|---|
| `run.status` Cancelled, Interrupted or Failed with no items | "cancelled" or "interrupted" message, no route |
| Exactly one item with this `jobId` (case-insensitive), `Available`, `Exact` or `Probable`, positive estimate attributed to Google Maps, non-empty `encodedPolyline` | Route on the Google map, plus the preview's own estimate |
| The same, without a polyline, or `InvalidGeometry` with a valid estimate | Estimate kept, "The route shape could not be shown", no map created |
| `InvalidOrigin`, `Unconfirmed`, `AreaOnly`, `Remote`, `BudgetExceeded`, `Unavailable`, `Stale`, or `InvalidGeometry` without an estimate | Plain-English message and translated reasons. Any polyline is ignored |
| Wrong job, several items, bad estimate or precision, malformed body | "The route could not be loaded", no route |

HTTP errors are classified by `classifyPreviewError` in `commute/errors.ts`, using the `ProblemDetails.title`:
- 503: `PreviewDisabled` or `Commute unavailable`.
- 409: `OriginRequired`, `MorningRequired`, `No eligible jobs`, or `Busy or settings changed`.
- 400, 401 and 403.
- Network loss.

No raw payload, exception text, coordinate or polyline is displayed or logged. A precision-5 polyline that cannot be decoded is never drawn and never patched.

## 2. Availability

The backend has no capability endpoint, so the frontend follows the contract's handoff: keep the preview unavailable until backend enablement and a browser key are confirmed. "View commute route" is enabled only when **all** of these hold:

1. `VITE_COMMUTE_ROUTE_PREVIEW_ENABLED=true`, set by the operator after confirming backend `GoogleMaps:Enabled` and `GoogleMaps:PreviewEnabled`. A browser key alone never enables it.
2. `VITE_GOOGLE_MAPS_BROWSER_KEY` is non-empty.
3. The page has a usable estimate for that job. Remote, OriginRequired, ineligible and failed jobs have no estimate, so the button is not shown.
4. No commute calculation or preview is running on the page. The preview reserves the page's single commute operation, the same as the server's one-run-per-user rule.
5. The server has not answered `503 PreviewDisabled` on this page. After that answer, the button stays disabled with "Route maps are turned off on the server." until the page reloads, and nothing is retried.

A departure at or after 12:00 gets `409 MorningRequired`. The settings page now warns about this under the departure time. Only the morning route exists: there is no evening or return trip.

## 3. Request and data lifecycle

- **One request per press.** The POST is started in the click handler, never in an effect, so React Strict Mode cannot repeat it. While a preview is open or pending, a second press does nothing.
- **Delivery.** Measurements and geometry come only from that POST's 200 body. They are held in the open dialog's state. A GET never supplies them, and replay reuses the same in-memory geometry.
- **Cleared when:**
  - the dialog closes;
  - `CommuteInformation` unmounts (navigation, logout and account switches remount pages);
  - commute settings change (the scope's version check clears estimates);
  - a recalculation replaces the page estimate the preview was opened for.

  A response that arrives after any of these is ignored.
- **Closing while pending:**
  1. The fetch is aborted. That only ends the wait, as the contract describes.
  2. The provider then reads `GET /runs/latest`. If the run differs from the one seen before the POST and is still active, it sends `POST /runs/{id}/cancel` with CSRF.
  3. It makes at most one more lookup after 1.5 s and no other retries. An older run is never cancelled.
  - Cancelling does **not** refund an attempt the server already counted.
- **Not stored:** no browser storage, cookies, URLs, query caches, analytics or logs.

## 4. Rendering and map cost

- **When the map loads:** the Google renderer is a lazy chunk. It mounts only after a renderable successful response. No map SDK is requested while browsing, on cards, or for failed or invalid routes.
- **Map lifecycle:**
  - One `google.maps.Map` per open dialog, created in an effect with `[]` dependencies. Re-renders and replay never recreate it.
  - Under Strict Mode the first effect pass is disposed before the asynchronous loader resolves, so one map is created (tested).
  - Closing removes the line and the three markers, clears their listeners and cancels animation frames.
- **Animation:**
  1. Fit the bounds.
  2. Show the A and B markers.
  3. After 250 ms, draw the line over about 2 s from the starting location along the real geometry.
  - Replay reuses the same map and geometry. Reduced motion shows the full route at once.
- **Attribution:** Google's own logo and terms on the map are not covered. The details panel says "Estimate and route from Google Maps."
- **Synthetic renderer:** used only by tests and the development-only demo, which is still excluded from production builds. Google geometry is never drawn on it, and a failed real route never falls back to it.

## 5. Browser key configuration

| Item | Value |
|---|---|
| Variable names | `VITE_GOOGLE_MAPS_BROWSER_KEY` (unchanged from Phase 6C) and `VITE_COMMUTE_ROUTE_PREVIEW_ENABLED` |
| Local file | `frontend/.env.local`. Ignored by `.gitignore` (`frontend/.env.*`, except `.env.example`) |
| Restart | Yes. Vite reads env files at start-up, so restart `npm run dev` after editing |
| Local origin | `http://localhost:5173` (Vite default). `/api` is proxied to `https://localhost:7241` |
| Website restriction | `http://localhost:5173/*` for development; add the production origin separately later |
| API restriction | Maps JavaScript API only |
| Key missing | The button stays disabled with "Route maps are not available yet." and no Maps script is requested |

```env
# frontend/.env.local (never committed)
VITE_GOOGLE_MAPS_BROWSER_KEY=YOUR_BROWSER_API_KEY
VITE_COMMUTE_ROUTE_PREVIEW_ENABLED=true
```

Vite compiles `VITE_` values into the browser bundle. That is expected for a browser key and is why it must be website- and API-restricted. It is never the backend `GoogleMaps:ApiKey` and is never set through .NET User Secrets.

## 6. Settings page wording

The location check now distinguishes these states:
- "Not saved yet. Save your starting location, then validate it."
- "Saved, not validated yet."
- A validated or failed result.
- "You have unsaved changes. Save them before validating."
- "You changed the starting location, so the earlier check no longer applies. Save it, then validate again."
- "Saved. The earlier check was for a different location, so validate it again."

No extra validation request is made. Two existing settings tests had their expected text updated to match the new wording; their checks are otherwise unchanged.

## 7. Tests

`frontend/src/commute/preview/RoutePreviewIntegration.test.tsx` (42 tests) uses deterministic fixtures, a fake `google.maps` and manual animation frames. It covers:
- **Request:** the authenticated, bodyless, CSRF-protected POST.
- **Response parsing:** the envelope, job id checks, precision-5 decoding (Google's reference polyline), and missing, invalid or undecodable geometry with the estimate kept.
- **Errors:** every HTTP title and outcome state, translated reasons, and a network loss.
- **Availability:** the default-off, flag and key matrix, and PreviewDisabled turning the preview off for the page.
- **Duplicates:** prevention, plus the shared operation lock.
- **Cancellation:** closing while pending and leaving the page both send a cancel. An unadmitted preview never cancels an older run.
- **Obsolete responses:** settings changes and recalculation.
- **Storage:** nothing is kept in browser storage or the URL.
- **Map lifecycle:** one map, including under Strict Mode; replay makes no new request or map; reduced motion; cleanup and focus return.
- **Attribution:** the Google Maps text is visible.

Two deliberate code breakages were each caught by these tests:
- Removing the cancel call failed the two cancellation tests.
- Adding an effect-triggered load failed the single-request and Strict Mode tests.

Shared change: `Modal` retries focus once in a microtask, because the opener can still be disabled at the moment the dialog unmounts.

## 8. Not verified / for live acceptance

- No live Maps JavaScript load, live route geometry or live Route Matrix call.
- No browser session against a backend with `PreviewEnabled` on.
- The planned live check: exactly one Dynamic Maps load, after the operator sets both variables and enables the backend switches.
- PostgreSQL.

## Acceptance update

The [integration report](../development/phase-6-acceptance.md) supersedes the earlier offline-only status. Closing now restores focus through the owning component after re-enabling the button. This correction passed offline. The live map warning and Matrix failure still require separately authorized verification.
