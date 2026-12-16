# Phase 6B commute API

All routes below are relative to /api/v1/commute. Cookie authentication, owner from principal only, private no-store. Mutations require X-XSRF-TOKEN from GET /api/v1/security/csrf-token. Errors use sanitized ProblemDetails. No GET initiates work.

| Method and path | Contract |
|---|---|
| GET /settings | Settings or 404 |
| PUT /settings | Replace with {address, kind, departureTime, transportMode, isEnabled}. Kind Address or Landmark. Defaults Address, 08:00 (HH:mm Malaysian time), Driving and true. Returns Settings including version. |
| DELETE /settings | 204, removes origin and personal results |
| POST /settings/validate | Validate saved enabled origin, returns completion with validation state |
| POST /jobs/{id}/route-preview | Bodyless single morning preview. See [preview contract](#single-job-route-preview). |
| POST /runs | Exactly {mode:"Single",jobId:guid} or {mode:"Recommendations"}. Server selects up to 20 current recommendations. No supplied arrays or user IDs. |
| GET /runs/latest or /runs/{runId} | Progress including id, status, total, processed, requestedAt and completedAt. Poll latest from a separate request while POST waits. |
| POST /runs/{runId}/cancel | Cooperative cancellation, 202 |
| GET /jobs/{jobId} | Current owner-specific commute state, also on JobDetail and Recommendation as commute |

POST work is queued. The initiating connection waits for a Completion with run progress and items. Available estimates include seconds, meters, departure and calculation UTC timestamps, traffic awareness, workplace precision and Google Maps attribution. Render attribution next to estimates, never persist the response or cache it in the browser. Disconnection can lose the estimate. Only explicit recalculation can replace it. No sorting by commute or use in digests. Best Match remains unchanged.

## Wire shapes

### Phase 6C consumption rules

1. Keep the initiating POST open. Its 200 body is the only delivery channel for either a single job or the ranked batch. Read each item's state, then estimate only for Available. Correlate by jobId. Missing values are unknown. Never render zero as a substitute.
2. While waiting, poll GET /runs/latest separately with the same authenticated session, then GET /runs/{runId} once the new run is identified. The previous latest can be returned before admission. A terminal poll is not a substitute for the POST body. The progress counter covers workplace resolution, so routing may still be running at total.
3. Send an explicit authenticated POST /runs/{runId}/cancel with CSRF to cancel. Closing a fetch or page only ends the wait after admission. The worker may still finish and consume budget. Poll until terminal. Never automatically repeat the initiating request.
4. Keep estimates only in the active view's memory. Show Google Maps attribution alongside the estimate, distinguish Probable from Exact and label traffic predictions as estimates. Exclude measurements from logging, analytics, durable state, service-worker caches and browser storage. Discard on navigation, refresh, owner or settings change and sign-out. Ignore late responses for superseded operations.
5. A reload can retrieve operational state only. An interrupted run is not replayed. Offer explicit recalculation when needed. A disabled or missing provider can yield Unavailable even on HTTP 200. Unconfirmed requires a better-supported input. BudgetExceeded must not trigger a retry. Saved settings alone do not guarantee a usable location.

Use Address for a numbered street or named residential building and Landmark for a named public destination. Include a comma-separated city or state. An unmatched qualifier, missing identity or ambiguous result yields Unconfirmed. Only independently verified destinations enter routing. A batch with one distinct validated destination uses Compute Routes. KL Sentral passed the revised check live. Matrix remains unverified.

The two examples in the table are shorthand. Use JSON strings, e.g. `{"mode":"Recommendations"}`. Unknown request members, including userId and job arrays, are rejected. A Single request accepts an Active or Candidate global job. A batch selects the first 20 current recommendations without client filters. A settings PUT is full replacement, including when disabling. Address must have 4–300 trimmed characters, no control characters or URL scheme delimiter. Provide the complete Malaysian address or public landmark. Validation checks geographic resolution only.

- Settings = {address, kind, departureTime, transportMode, isEnabled, version}. Version is an opaque UUID. The origin appears only on the owner's settings responses.
- Progress = {id, status, total, processed, requestedAt, completedAt?}. UTC timestamps. Status is Queued, Running, Succeeded, Partial, Failed, Cancelled or Interrupted. Processed counts jobs examined for workplace evidence, so it can reach total while routing is still pending. Validation has zero jobs.
- Completion = {run: Progress, items: Outcome[], validation: string|null}. HTTP 200 includes terminal failures. Validation returns Valid, Unconfirmed, BudgetExceeded or Unavailable and no job items. There is no later measurement retrieval. An ambiguous result must never be interpreted as a successful validation.
- Outcome = {jobId, state, precision, estimate: Estimate|null}. Precision Exact requires job-specific evidence. Probable is an independently supported office and the specific workplace remains uncertain. AreaOnly and Unknown have no estimate. Remote is a separate condition and has no distance or duration. AreaOnly and Remote are resolved non-routing outcomes for progress purposes.
- Estimate = {seconds: int, meters: int, departureUtc, calculatedUtc, traffic: "TrafficAware", attribution: "Google Maps", freshness: "ResponseOnly"}. Values are positive, one-way and approximate. Never substitute zero when unavailable.
- GET jobs returns {jobId, state}. Job Explorer GET /api/v1/jobs/{id} and both recommendations responses add a top-level commute string on each detail or recommendation. States are NotCalculated, Pending, Remote, AreaOnly, Unconfirmed, OriginRequired, BudgetExceeded, Unavailable and Stale. Available exists only on the initiating POST. GET /api/v1/recommendations accepts omitted sort or sort=BestMatch. Other sorts return 400 even when there is only one page.

Anonymous access returns 401. Invalid CSRF or input returns 400. Missing settings or an absent/inaccessible run returns 404. Disabled or missing origin, no eligible jobs, overlap, saturation, concurrent settings changes or terminal cancellation return 409. Unmigrated or unavailable storage and decryption errors return 503. Cancel acceptance does not refund attempts. Try GET runs/latest to recover operational progress after a disconnect. Do not automatically repeat the POST.

## Transient validation diagnostics

Completion.reasons describes origin validation. Each Outcome.reasons describes that job or its shared origin failure. Both are optional arrays of application codes. Treat absent or null as no additional detail. State remains authoritative. Never store these codes or use them to infer an address.

- NoCandidates, MultipleCandidates, IdentityMismatch, GeographicMismatch, InsufficientPrecision, AddressComponentMismatch and UnsupportedLocationType describe validation gates. Multiple checks can fail together.
- InsufficientWorkplaceEvidence indicates missing or conflicting workplace evidence before provider validation.
- ProviderUnavailable and BudgetExceeded distinguish operational failures from rejected evidence.

Only the initiating authenticated POST can carry these diagnostics. GETs remain operational. No free text, provider content, identifiers, measurements or location inputs in reasons.

## Single-job route preview

POST /api/v1/commute/jobs/{id}/route-preview with no body or query. Admin or User cookie and X-XSRF-TOKEN required. A nonempty eligible job UUID selects the destination. The server owns both endpoints. Enabled settings must specify a morning time before 12:00 Malaysia time. Only the next weekday drive from origin to workplace is supported.

HTTP 200 uses Completion. Check run.status first (Cancelled, Interrupted or Failed may have empty items). Otherwise read the sole matching items[0]. Only state Available with precision Exact or Probable carries encodedPolyline (Google encoded polyline, precision 5, origin first) and estimate (seconds, meters, departureUtc and calculatedUtc ISO UTC, traffic TrafficAware, attribution Google Maps, freshness ResponseOnly). InvalidGeometry may carry a valid textual estimate only. Other states include Remote, AreaOnly, Unconfirmed (workplace), InvalidOrigin, BudgetExceeded, Unavailable and Stale. Inspect reasons when present. No route on any of those paths.

400 invalid input or CSRF, 401 unauthenticated, 403 forbidden, 404 unmatched path, 409 OriginRequired, MorningRequired, No eligible jobs or Busy or settings changed, 503 PreviewDisabled or Commute unavailable. Check ProblemDetails.title. Poll and cancel via the existing run endpoints. Client disconnect abandons delivery only. No GET replay, automatic retry or recovery. Discard obsolete responses after settings, account or job changes.

Claude handoff: implement RoutePreviewProvider with kind google and load(jobId, signal). Use the existing authenticated request and CSRF helpers once per explicit open. Verify the jobId, run, state and estimate, return { encodedPolyline } to the Google renderer only. Keep the existing textual details on failure. Use the same map and in-memory geometry during replay. Clear on close, navigation or invalidation. Keep available false until backend enablement and separate restricted browser key are confirmed.
