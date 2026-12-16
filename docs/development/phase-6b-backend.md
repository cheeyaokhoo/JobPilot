# Phase 6B • Commute Intelligence backend

16 December 2026 · master, HEAD 4332f5d · **Offline acceptance PASS · live acceptance PARTIAL**

## Single-job morning route preview • 16 December 2026

**Phase 6B preview implementation and offline verification PASS. Live preview, real frontend integration and browser loads NOT RUN. Phase 6 overall PARTIAL. Production BLOCKED.** Phase 6C UI implementation was already accepted separately. The earlier Matrix entries below are historical. This extension made zero live provider requests and consumed no historical allowance.

### Implementation and handoff

Audit found no geometry in either existing routing mask. The single-job endpoint, runtime OpenAPI metadata and [wire contract for Claude](../api/phase-6-commute-intelligence-contract.md#single-job-route-preview) reuse the existing Completion envelope. The provider receives server-validated place IDs. Only a dedicated preview may request a precision-5 overview. Existing single and batch calls keep their original masks. No alternative route or synthetic fallback. Review the [architecture and official sources](../architecture/phase-6-commute-intelligence.md#phase-6b-optional-single-job-preview--16-december-2026) for quality, limits, billing and display restrictions.

POST /api/v1/commute/jobs/{id}/route-preview uses the normal authenticated cookie and CSRF header. No body. Server flags GoogleMaps.Enabled and GoogleMaps.PreviewEnabled default false. Use a private server key. The existing UI still uses its disabled adapter. Its load method should extract only items[0].encodedPolyline after checking the job, state and estimate, draw on Google Maps only and discard on close. No React changes. The Phase 6C note describing the missing contract reflects the earlier UI delivery.

Workplace evidence, diagnostics, owner gate, cancellation, restart handling and settings checks are shared. One Preview debit uses one Compute Routes Pro request. Limits are 3 per owner/day, 30 globally/day and 660 globally/month within 200 daily and 4500 monthly combined. Ordinary allowance remains 20 per owner/day. Zero retries. Dispatches are charged even on timeout or cancellation. The browser has independent billing. Preview results exist only in the waiting POST, including a text-only estimate for InvalidGeometry. GET history exposes progress only. No new table, schema change or actual migration.

### Verification

- Baseline 588 passed. Final 602 passed, zero failed or skipped. The 14 new cases include authorization, role isolation, settings, flags, malformed and excessive geometry, cancellation, disconnected waiters, invalid provider responses, duplicate work, rejected locations and concurrent last-slot reservations. Existing OpenAPI assertions now verify eight commute paths, cookie security, the CSRF header and geometry schema.
- Fake provider checks include dispatch mask, traffic mode, preview-only charging, cancellation with a committed debit, no replay, log checks and unchanged ordinary routes. Full suite includes matching, recommendations, Explorer, personal jobs, Matrix, migration and interrupted-run coverage. No production logging or browser compliance certification.
- Build clean. NuGet transitive audit clean across seven projects. SQLite fresh and Phase 5 upgrade in memory passed. Both EF models matched snapshots with tools 10.0.12 versus runtime 10.0.16 warning. PostgreSQL runtime NOT RUN. Whitespace checks passed. Prior 354 frontend tests belong to the separate Phase 6C run.
- Master 4332f5d, no staging, commit or push. Development database and sidecar hashes match the earlier ledger. No credential changes, external Maps, AI, discovery or browser activity. No new dependencies. Single-instance execution only. Live geometry size and plausibility thresholds still need calibration.

### Phase 6D proposal only • separate authorization required

All rows require explicit approval, zero retries, public Malaysian inputs, disposable SQLite where applicable, no saved IDs, payloads, geometry, measurements, screenshots or URL logs. Record only sanitized outcomes and debits. Recheck pricing, masks, credentials and quotas before dispatch. Stop on ambiguity, unconfirmed coordinates, unexpected service, invalid results, missing reservations, privacy issues or any cap risk. No replacement searches. Maximum USD before tax assumes exhausted free usage.

| Purpose | Maximum events | Internal route units | SKU and upper USD | Credentials and stop condition |
|---|---|---:|---|---|
| Direct Matrix index and measurement verification | 1 Matrix request, one origin and two independently confirmed public road-access coordinates | 2 | Matrix Pro 0.020 | Restricted server key. Use an isolated provider harness with the production matrix parser. Require two distinct valid elements and no fallback. No Places calls or production rule changes. |
| Direct geometry verification | 1 detailed Compute Routes request with independently verified public endpoints | 1 | Routes Pro 0.010 | Restricted server key. Check precision, bounds, positive measurements and traffic status. Stop on invalid geometry. |
| Application POST and owner controls | 1 geocode, 1 IDs-only text search, 1 Pro details, 1 preview, at most 4 provider calls | 1 | Geocoding 0.005 + IDs 0 + Details Pro 0.017 + Routes Pro 0.010 = 0.032 | Server key and disposable cookie/CSRF. KL Sentral to synthetic Menara Kuala Lumpur workplace. Stop on failed identity, missing attribution, stale publication or GET replay. |
| Google renderer and progressive animation | 1 Dynamic Maps load in the same open application view as the previous row | 0 | Dynamic Maps 0.007 | Separate restricted browser key. Require prior renderer integration and simultaneous approval for application test. No second preview. Verify attribution, replay and cleanup. Stop on failed load or new billable event. |

Combined upper estimate USD 0.069 for six server requests, four route units and one browser map load. Browser asset HTTP traffic is distinct from billable map loads. If a shared session is impossible, defer browser verification. No Phase 6D work started.

## Final Matrix verification • 16 December 2026

**Phase 6B PARTIAL. Phase 6C readiness PARTIAL.** This checkpoint supersedes the historical totals below. Hold full integration. No Phase 6C implementation or actual migration.

The application now reports independent location gates in transient reasons arrays. See the [contract](../api/phase-6-commute-intelligence-contract.md). A numbered street fixture returned both InsufficientPrecision and AddressComponentMismatch. This fixture cannot reconstruct the earlier library rejection. Zero and multiple candidates have distinct tests. Run history and GET did not expose the fixture reason. No schema change.

### Approved plan and observed usage

The owner approved up to ten additional requests, two elements and USD 0.10 before tax. The isolated guard narrowed this to one Malaysia geocode, three IDs-only searches, up to three Pro details and one Pro Matrix (two elements), USD 0.076 maximum. No single route, retries, DeepSeek or company searches. The field masks below match the guard and adapter. [Global prices](https://developers.google.com/maps/billing-and-pricing/pricing) assume no remaining free allowance. No invoice was checked.

| Service and mask | Additional | Cumulative | Added USD |
|---|---:|---:|---:|
| Geocoding Essentials v3 country MY | 1 | 4 | 0.005 |
| Text Search Essentials IDs Only — places.id,nextPageToken | 3 | 6 | 0 |
| Place Details Pro — addressComponents,types,displayName | 1 | 4 | 0.017 |
| Compute Routes Pro disabled for this session | 0 | 1 | 0 |
| Matrix Pro — originIndex,destinationIndex,status,condition,duration,distanceMeters,fallbackInfo | 0 | 0 | 0 |
| Total HTTP | 5 | 15 | 0.022 |

Additional route elements 0, cumulative 1. Estimated cumulative upper cost USD 0.098 before tax (0.076 historical plus 0.022). Every send followed a committed reservation read independently from disposable SQLite. All five HTTP responses were 200.

1. KL Sentral passed Landmark geocoding. Menara Kuala Lumpur passed search and details.
2. Pavilion Kuala Lumpur returned MultipleCandidates. The sole reserve, Suria KLCC, also returned MultipleCandidates. Neither qualified for details. All three search slots were used.
3. The live fixture failed its two-destination prerequisite. Provider Matrix **NOT RUN**. Application Matrix **NOT RUN**. No two-element debit, live Matrix indexes, traffic state, measurements, synthetic job correlation or Matrix POST delivery verified. No identifiers retained. A fresh attempt would require a newly approved location plan. Do not pick a first hit.
4. The fixture used synthetic jobs and the production adapter separately from workplace resolution. Only the Menara label passed the application precise-address heuristic. Neither mall label alone qualified as workplace evidence. This is an independent barrier to full application execution.

### Regression and safety

47 focused commute tests passed. Full backend 588 passed (585 prior plus three diagnostic cases), zero failures or skips. Solution build clean. Transitive audit clean for seven projects. Both EF snapshots match, with the existing tools 10.0.12 versus runtime 10.0.16 warning. Git whitespace checks passed. PostgreSQL runtime NOT RUN. Offline fixtures cover partial and malformed matrix rows, duplicates, protected progress, owner cancellation, settings replacement, isolation, debit durability, attribution, no-store and response-only delivery. Previous live single-route evidence remains valid for that operation only.

The verification used disposable in-memory SQLite. The temporary fixture and sanitized log were removed. Development SQLite, WAL and SHM hashes remain as recorded below. No credentials changed, no provider payloads saved, no frontend or matching edits, no scheduling or global enablement, staging, commits or pushes.

## Location correction and final routing verification

**Phase 6B PARTIAL · Phase 6C readiness PARTIAL**. The contract is available for planning. Hold full integration pending live matrix verification. No frontend work started. This section supersedes both earlier checkpoints below.

The old universal rooftop check rejected a unique landmark without checking its name. The original Menara Maxis display name was discarded. Formatting, translation, alias, extra geography and wrong building cannot be distinguished retrospectively. No exception or speculative alias was added. See the [precision policy](../architecture/phase-6-commute-intelligence.md). Exact still requires explicit job evidence and Probable requires trusted independent office evidence. Neither follows from a place lookup alone.

Fourteen new offline cases initially produced nine failures and five passes. All fourteen now pass alongside the previous 571. They exercise street number and interpolation, station, mall, premise, ambiguity, broad or approximate results, geography and deterministic building variants. Existing tests cover unresolved workplaces, Exact and Probable, partial matrix handling, progress, cancellation, origin replacement, disconnect and non-replay.

### Additional live session

The disposable in-memory SQLite API used cookie authentication, CSRF, synthetic recommendations and a guarded HTTP handler. To avoid another uncertain Menara Maxis lookup, the second synthetic ad used [the National Library’s published address](https://www.pnm.gov.my/pnm/resources/UploadFile/Warga_PNM/Buku%20Panduan%20Perpustakaan%20Khusus%20Edisi%20Ketiga.pdf#page=4), 232 Jalan Tun Razak, Kuala Lumpur. This implies no employment relationship.

| Service | Additional | Cumulative | Additional USD |
|---|---:|---:|---:|
| Geocoding Essentials | 2 | 3 | 0.010 |
| Text Search IDs Only | 1 | 3 | 0 |
| Place Details Pro | 1 | 3 | 0.017 |
| Compute Routes Pro | 1 | 1 | 0.010 |
| Matrix Pro | 0 | 0 | 0 |
| Total | 5 | 10 | 0.037 |

The masks and pricing sources in the original table below still apply. Preflight maximum USD 0.057 additional. Cumulative estimated upper cost **USD 0.076 before tax** including prior 0.039. One of three elements used. Each dispatch checked the committed debit through a separate context. Five HTTP 200 responses. No retry, company search or DeepSeek. The remaining matrix allowance cannot fund fresh location validation. No IDs or measurements retained for another attempt.

- KL Sentral passed Landmark validation. Menara Kuala Lumpur passed Places validation. The library returned one non-partial, non-approximate result but failed the strict workplace gate. Diagnostics cannot isolate rooftop precision versus type, ID or address-component mismatch. Street jobs stayed Unconfirmed.
- **Compute Routes PASS**. One distinct destination triggered the ordinary single-route path. The guard checked DRIVE, TRAFFIC_AWARE and the next weekday 08:00 Malaysia departure against the backend clock. Positive seconds and meters parsed without fallback. Tower items returned Available with TrafficAware and Google Maps attribution. This checks prediction mode, not real-world travel accuracy.
- **Matrix NOT RUN**. Two validated destinations were unavailable. Live index correlation, job association and two-element accounting remain unverified. A new bounded approval would need location checks as well as Matrix.
- **Transient delivery PASS** for this drive. Progress GET succeeded during the operation. Initiating POST and run GET returned 200 with no-store. GET had no meters and no Available record was stored. Schema and offline tests cover non-persistence, cancellation and obsolete publication. No live cancellation or origin replacement. No raw responses saved.

Solution build clean, 585 passed, zero failures or skips. No vulnerable packages across seven projects including transitives. Both EF snapshots unchanged with the existing CLI 10.0.12 versus runtime 10.0.16 warning. PostgreSQL runtime and actual migration NOT RUN. Development database, WAL and SHM hashes match below. Temporary fixture and log removed. No credential, global enablement, ranking, frontend, staging, commit or push changes.

## Original authorized Google Maps session

This section supersedes the earlier proposal and offline-only status below. The session ended with five HTTP 200 responses. No live route or matrix was dispatched. The accepted design requires an unambiguous rooftop origin and matching building identity. No alternatives, retries or broader matching were used to obtain a passing result.

The existing IConfiguration value matched the local .NET User Secrets key. Credential present **YES**. The isolated API used a fresh SQLite file migrated through AddCommuteIntelligence. Cookie login, CSRF, protected Landmark settings, four synthetic RuleOnly recommendations and disabled research were checked before enabling dispatch. The test harness used production GoogleMaps and CommuteBudget with a one-session network guard. It allowed only the proposed public locations and Google hosts, checked masks in the adapter preflight and compared committed debits from a separate database context before each send. No redirects, retries or availability probes.

| Service | Attempts / ceiling | SKU and mask | Upper cost USD |
|---|---:|---|---:|
| Geocoding | 1 / 3 | Geocoding Essentials, v3 country MY | 0.005 |
| Places Text Search | 2 / 3 | Essentials IDs Only, places.id and nextPageToken | 0 |
| Place Details | 2 / 3 | Pro, addressComponents, types and displayName | 0.034 |
| Compute Routes | 0 / 1 | Pro, routes.duration, routes.distanceMeters, fallbackInfo | 0 |
| Compute Route Matrix | 0 / 1 | Pro, originIndex, destinationIndex, status, condition, duration, distanceMeters, fallbackInfo | 0 |

Total 5/11 HTTP requests, 0/3 route elements. The proposed ceiling was USD 0.096. The incurred list-price upper estimate is **USD 0.039 before tax**, assuming no remaining free allowance. Actual invoice cost was not queried. See [global pricing](https://developers.google.com/maps/billing-and-pricing/pricing), [Text Search masks](https://developers.google.com/maps/documentation/places/web-service/text-search), [Place Details masks](https://developers.google.com/maps/documentation/places/web-service/place-details) and [Routes billing](https://developers.google.com/maps/documentation/routes/usage-and-billing).

- **KL Sentral, Kuala Lumpur, Malaysia.** One geographically consistent result with no partial flag, but below the required rooftop precision. POST validation returned Failed / Unconfirmed. Its concurrent progress GET returned HTTP 200. This blocks both routing operations.
- **Menara Maxis, Kuala Lumpur.** One search candidate. Details did not meet the normalized name comparison. Identity remains unconfirmed. The response does not establish why the name differed.
- **Menara Kuala Lumpur, Kuala Lumpur.** One candidate. Name, geographic and type checks passed. Building identification alone never establishes employment there.
- After origin rejection, the two building checks used the production Places adapter independently under a separate disposable accounting run. They were not completed commute calculations. No live Remote or AreaOnly batch, ETA, matrix correlation or traffic prediction was verified. No replacement searches. DeepSeek and external research requests both zero.

### Delivery, privacy and recovery

1. Both single and batch POST requests remain open until the queued worker completes. Progress and completion have separate channels.
2. Only the initiating POST can supply items[].estimate.seconds and meters. Require positive values, a future departure at dispatch and TrafficAware. Render the Google Maps attribution with the estimate. No route measurements were returned live.
3. GET runs/latest can be polled while POST is pending. Continue with the new run ID. Progress counts workplace resolution and may reach total before the network operation ends.
4. Another authenticated request from the owner may cancel an active run with CSRF. A 202 acknowledges the request. Reservations remain charged.
5. After admission the worker has an independent token. A disconnected caller loses delivery even if the calculation succeeds. This was verified with a blocked fake route and client cancellation.
6. Refresh recovers metadata only. No automatic retry. Host restart marks unfinished work Interrupted without replay.
7. Settings replacement changes version and cancels active work. Publication rechecks ownership, version, job freshness and eligibility. Ignore late responses already committed before a settings change.
8. GET does not reconstruct estimates. Successful route operations persist Stale for subsequent reads. No persistent sorting, cross-request measurements or Digest reuse. See the [frontend handoff](../api/phase-6-commute-intelligence-contract.md).

Two disposable run rows contained exactly five debit entries with time, service and units. Zero CommuteResults rows, no private plaintext origin in its protected field, no route content in run payloads or JSON. No route response existed to persist. Logging providers were cleared on the temporary host. No provider response files, captures, route artifacts or backups were made. Temporary host, database and sidecars removed. Fake-provider tests cover owner and Admin boundaries, private no-store, redaction, attribution, cancellation and GET behavior. Real route display and external telemetry compliance remain unverified.

### Correction and final verification

An offline regression reproduced a false positive when the returned place name matched only the advertised city. GoogleMaps.Place now rejects locality or state as the building identity and requires a separate geographic match. No weaker landmark threshold or guessed building alias was introduced. No further paid requests followed this correction.

CommuteIntegrationTests added four cases covering a synthetic non-rooftop landmark, two building identity failures and disconnection with no GET replay. Extended the initiating-POST test to check attribution, traffic and response lifetime. The city-only test failed before correction. Final backend build 0 warnings and 0 errors, 571 passed, 0 failed or skipped. NuGet transitive audit clean across seven projects. Both EF snapshots consistent. EF tools 10.0.12 warn about runtime 10.0.16. Whitespace checks passed. No frontend changes or frontend test run.

| Verification | Verdict |
|---|---|
| Google Maps credential preflight | PASS |
| Live Geocoding | PARTIAL — access works, origin unusable |
| Live Places Text Search | PASS — two unique candidate responses |
| Live Place Details | PARTIAL — one validated building |
| Live Compute Routes | NOT RUN |
| Live Route Matrix | NOT RUN |
| Traffic-aware routing | PARTIAL — offline only |
| Transient result delivery | PASS offline, live estimates NOT RUN |
| Background progress and cancellation | PASS — live poll and offline cancellation |
| Budget enforcement | PASS — five durable debits, matrix accounting offline |
| Provider data compliance | PARTIAL — no live route display to verify |
| Privacy and user isolation | PASS for tested scope |
| Backend regression | PASS |
| Live DeepSeek company research | NOT RUN — tool spending ceiling unresolved |
| Actual development database migration | NOT RUN — main, WAL and SHM hashes unchanged |
| PostgreSQL runtime | NOT RUN |
| Phase 6B final acceptance | PARTIAL |
| Phase 6C readiness | PARTIAL — offline contract only |

Before another live session, decide whether to retain rooftop-only validation with different approved inputs or adopt a narrowly verified landmark policy. Confirm acceptable building names independently. Further live requests and actual database migration need separate authorization. No Phase 6C work, credential edits, staging, commits or pushes.

## Historical offline baseline

See the [architecture and official provider audit](../architecture/phase-6-commute-intelligence.md) and [wire contract](../api/phase-6-commute-intelligence-contract.md). This is a backend deliverable. No live provider or actual development migration approval was assumed.

## Decisions and implementation

Google Maps only. The owner approved delivering route measurements exclusively on the initiating POST, durable progress and accounting, and deferring persistent commute sorting and Digest reuse. The Google latitude/longitude exceptions do not establish a duration or distance cache lifetime. No coordinates, route metrics, provider identifiers or raw responses are saved. Available becomes Stale on subsequent reads. Known and unknown routes are never assigned substitute values.

Under /api/v1/commute use GET/PUT/DELETE settings, POST settings/validate, POST runs, GET runs/latest and runs/{id}, POST runs/{id}/cancel and GET jobs/{id}. Runtime OpenAPI includes cookie and anti-forgery metadata. Settings support one protected Address or Landmark per owner, Driving and configurable morning departure. Poll latest concurrently with the initiating POST. There is no scheduled, page-load or automatic repeat operation. MatchingStore determines the current ranked batch before any route call. A single job must be Active or Candidate. No algorithm changes. BestMatch only, no partial page sorting.

The worker resolves ad evidence and verified public offices conservatively, separates Remote from hybrid and leaves broad or conflicting locations unrouted. Exact is an ad-based decision subject to geographic checks. Probable is still uncertain. Matching name, region and country are required for building search. Street geocoding requires an unambiguous Malaysian rooftop result. This may reject plausible sites, landmarks and multilingual variants. No distance-to-home heuristic chooses workplaces.

The production research provider is disabled in code. Offline tests supply independent evidence. A dedicated public-only query and instructions isolate research from semantic-3. Native [DeepSeek web tools](https://api-docs.deepseek.com/guides/web_tools/) exist, but no safe pre-dispatch search-tool ceiling has been verified. Research cannot consume Google Jobs or matching allowances. Do not enable model-backed research without an independently enforceable tool budget and evidence verification. No arbitrary URL fetching was added.

Global research has a seven-day successful lifetime or three-day miss cooldown. Job-specific records hold source and fingerprint metadata. The owner-specific result table holds state only. Deduplication of identical addresses and place IDs is confined to one calculation. Run reservations are separately committed before dispatch, serialized on one instance and retained on error, cancellation and restart. Limits are 20 daily route elements per owner, 200 globally each day and 4,500 each month. Daily service caps are 30 each for Geocoding, Text Search and Details, ten company investigations and zero model/search-tool calls. No automatic retries. Validation also spends budget. Polling never spends it.

### Changed files

- Domain/Commute/Commute.cs and Application/Commute/Contracts.cs under their respective backend projects. Five EF entities, DTOs, provider boundaries, evidence and time policies.
- Infrastructure/Commute/{CommuteBudget,CommuteWorker,Commutes,GoogleMaps,Workplaces}.cs, DependencyInjection.cs and Persistence/JobPilotDbContext.cs. Settings protection uses a dedicated purpose plus the principal ID. No secret values in configuration. Production key-ring protection and backup are deployment prerequisites.
- API/CommuteEndpoints.cs, Program.cs, appsettings.json, ExplorerEndpoints.cs, MatchingEndpoints.cs, Application/Explorer/ExplorerContracts.cs and Infrastructure/Matching/MatchingStore.cs. Only recommendation presentation metadata was added to the matching record.
- SQLite 20261215182245_AddCommuteIntelligence and PostgreSQL 20261215182249_AddCommuteIntelligence with designers and both model snapshots. Only additive tables and indexes. No startup migration. UTC timestamps, settings version and run status concurrency tokens, filtered unique unfinished-owner index. Delete settings to remove personal results. Account deletion detaches run debits and leaves global evidence intact.
- JobPilot.Tests/CommutePolicyTests.cs, CommuteIntegrationTests.cs and CommuteMigrationTests.cs. This report, linked architecture and API documents, README, changelog and project status.

## Verification and limitations

| Area | Verdict | Evidence or limitation |
|---|---|---|
| Provider capability audit | PASS | Official Google and DeepSeek documentation reviewed. No inference from a consumer UI. |
| Provider compliance audit | PASS | Conservative storage boundary approved. Live terms, billing account, disclosures and attribution still require deployment review. |
| Commute settings | PASS | Authenticated create/replace, validation, defaults, disable, delete and invalid input. |
| Encryption and privacy | PASS | Ciphertext differs from input, owner-specific purpose separation, corrupted data fails closed, fake error and logger redaction. No private coordinates stored. Automated checks cannot certify proxy logs, external telemetry or production keys. |
| Workplace resolution | PASS | Explicit, conflicting, unconfirmed, region only, remote, hybrid and verified office cases. Narrow language rules, no proof of real-world address accuracy. |
| Google Maps offline integration | PASS | Named fake HTTP handler exercises Geocoding, Text Search, Details, Routes and Matrix. Tests inspect outgoing mode and traffic settings, indexes, failures, missing values and fallback rejection. |
| Company research offline integration | PASS | Fake office verification, rejected provenance, prompt injection, deceptive URLs, independent reuse and cooldown. |
| Company research live capability | PARTIAL | Native tool documented. No live adapter enabled and no verified search-call cap. |
| Traffic-aware routing | PASS | Offline future weekday and month/year boundary tests, traffic request and positive units. |
| Budget enforcement | PASS | Exact limits, concurrent reservations, pre-dispatch debit during held request, failure, cancellation and restart. Single process only. |
| Compliant data reuse | PASS | No cross-request measurements. Reuse limited to independently obtained evidence and within-operation deduplication. |
| Background execution | PASS | Authenticated single and ranked batch operations, partial matrix, overlap, cancel, recovery, changed settings and stale job rejection. |
| Recommendation integration | PASS | Top 20, identical scores/order, stable second page and unsupported sort rejection. |
| Commute sorting | NOT RUN | Deferred by owner. No persistent or current-page commute sort. |
| User isolation | PASS | Owner-only principal, Admin receives no other user's settings, results or run access, anonymous 401 and missing CSRF 400. |
| Backend regression | PASS | 567 passed, 0 failed, 0 skipped, including the existing 541. |
| SQLite migration rehearsal | PASS | In-memory fresh and Phase 5 upgrade, preservation of existing job and matching score, unique constraints, deletion rules, integrity and foreign-key checks. |
| PostgreSQL runtime | NOT RUN | SQL generated, five CREATE TABLE statements, timestamps, FKs, filtered unique index, no drops or alterations. Production deployment blocked. |
| Live Google Maps verification | NOT RUN | No approval or configured local key. |
| Live company research verification | NOT RUN | No tool allowance. |
| Actual development database migration | NOT RUN | Phase 5 database retained. |
| Phase 6B offline acceptance | PASS | Owner-approved transient scope. |
| Phase 6C readiness | PARTIAL | Ready for contract-based offline integration. Provider UI, attribution, privacy and live end-to-end behavior unverified. No frontend work started. |

### Test ledger

Restore, full JobPilot.slnx build (zero compiler warnings/errors), dotnet test backend/JobPilot.Tests --no-build, transitive NuGet audit (no vulnerabilities reported for seven projects), both EF has-pending-model-changes checks and PostgreSQL upgrade script generation succeeded. EF CLI 10.0.12 warns about runtime 10.0.16. Git whitespace checks covered tracked and untracked source. Frontend tests were not rerun. Existing frontend work was left intact. Tracked frontend diff hash stayed 65c0f2688645c354f3e2468bcdfff57b0c8f036d.

67 targeted existing tests passed. An initial test compilation found incompatible anonymous fake response types. The first focused run then rejected fixture 3 as Unknown (409) and omitted it from the matrix, leaving one destination. Corrected tests use eligible fixture 7 without changing eligibility. 24 focused tests and the initial 565-test suite passed. Added disabled-provider, cooldown and log checks. Final run passed 567 in 56 seconds. No real Maps, DeepSeek, third-party research, discovery or application requests.

### Bounded live verification proposal • not authorized

Use a fresh synthetic SQLite database, synthetic user, allowlisted public inputs and explicit dispatch counters. Require an approved billed Google Cloud project with Geocoding API, Places API (New) and Routes API. Restrict server API and IP usage, ensure applicable terms, public privacy disclosure and attribution, and check quota and current pricing before dispatch. GoogleMaps:ApiKey was absent in local .NET User Secrets. Use that server-only key or GoogleMaps__ApiKey from approved secret management. GoogleMaps:Enabled defaults false. Never put the credential in a command transcript, source or client. Enable only on the disposable host after approval.

Origin landmark **KL Sentral, Kuala Lumpur, Malaysia**. Validate once. A single explicit workplace uses **Menara Maxis, Kuala Lumpur**. A recommendation batch uses that building and **Menara Kuala Lumpur, Kuala Lumpur** as explicit synthetic ad locations. Include an area-only **Kuala Lumpur** control and a remote control. Do not claim these buildings are an employer's actual workplaces. Reuse no route across operations. Fail closed on ambiguity, mismatched names, missing locality or non-rooftop origin. No replacement searches. Office-research cases with one or multiple locations remain synthetic and offline.

| Method and URL | Maximum | Global SKU and monthly free cap | First paid USD per 1,000 |
|---|---:|---|---:|
| GET https://maps.googleapis.com/maps/api/geocode/json | 3 | Geocoding Essentials 10,000 | 5 |
| POST https://places.googleapis.com/v1/places:searchText | 3 | Text Search Essentials IDs Only unlimited | 0 |
| GET https://places.googleapis.com/v1/places/{id} | 3 | Place Details Pro 5,000 due to displayName | 17 |
| POST https://routes.googleapis.com/directions/v2:computeRoutes | 1 | Compute Routes Pro 5,000 | 10 |
| POST https://routes.googleapis.com/directions/v2:computeRouteMatrix | 1 request, 2 elements | Compute Route Matrix Pro 5,000 elements | 10 |

Maximum 11 HTTP calls, three route elements. [List-price estimate](https://developers.google.com/maps/billing-and-pricing/pricing) assuming all paid caps exhausted is USD 0.096 before taxes or currency conversion. Confirm masks against the [Places field table](https://developers.google.com/maps/documentation/places/web-service/data-fields). Stop before dispatch if SKUs or limits differ. No guaranteed free usage. Zero retries, zero DeepSeek model requests, zero tokens, zero web search/read tools, zero SerpApi calls.

Accept only correct correlation, one future weekday traffic-aware driving estimate per resolved destination with positive seconds and meters, no route for remote or area-only jobs, verified debits, adjacent Google Maps attribution and no persistence. Do not save provider payloads, measurements or screenshots containing provider content. Report sanitized status, counts and rejection reasons. Disconnect or timeout must not auto-repeat.

## Workspace safety

master remained at 4332f5d with no staged changes. Existing changes covered Phase 3–5 and documentation. No commits, pushes, branches, provider account changes, credentials or actual database migrations. The 130 jobs, 219 listings and eleven migrations are the Phase 5 baseline, not a new live database query. Development SHA-256 before and after:

- Main 6AB21A95B16525582FD3CCD175647C8292BD5CACA861935131915B35F67DA071
- WAL E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855
- SHM FD4C9FDA9CD3F9AE7C962B0DDF37232294D55580E1AA165AA06129B8549389EB

<details>
<summary>Baseline path inventory (25 modified, 117 untracked, excluding Phase 6B additions)</summary>

```text
 M CHANGELOG.md
 M README.md
 M backend/JobPilot.API/ExplorerEndpoints.cs
 M backend/JobPilot.API/Program.cs
 M backend/JobPilot.API/appsettings.json
 M backend/JobPilot.Application/Explorer/ExplorerContracts.cs
 M backend/JobPilot.Infrastructure/DependencyInjection.cs
 M backend/JobPilot.Infrastructure/Explorer/JobExplorer.cs
 M backend/JobPilot.Infrastructure/Persistence/JobPilotDbContext.cs
 M backend/JobPilot.Migrations.PostgreSql/Migrations/JobPilotDbContextModelSnapshot.cs
 M backend/JobPilot.Migrations.Sqlite/Migrations/JobPilotDbContextModelSnapshot.cs
 M backend/JobPilot.Tests/ExplorerTests.cs
 M docs/PROJECT_STATUS.md
 M docs/api/phase-3-job-explorer-contract.md
 M frontend/src/admin/GenerateInvitationDialog.tsx
 M frontend/src/components/AppHeader.tsx
 M frontend/src/components/Modal.tsx
 M frontend/src/main.tsx
 M frontend/src/pages/AdminDashboardPage.test.tsx
 M frontend/src/pages/App.tsx
 M frontend/src/pages/HomePage.tsx
 M frontend/src/pages/SearchProfilePage.test.tsx
 M frontend/src/pages/SearchProfilePage.tsx
 M frontend/src/services/api.test.ts
 M frontend/src/services/api.ts
?? backend/JobPilot.API/MatchingEndpoints.cs
?? backend/JobPilot.API/PersonalJobEndpoints.cs
?? backend/JobPilot.Application/Matching/MatchingPolicy.cs
?? backend/JobPilot.Application/Matching/SkillEvidence.cs
?? backend/JobPilot.Application/PersonalJobs/Contracts.cs
?? backend/JobPilot.Domain/Matching/MatchingRun.cs
?? backend/JobPilot.Domain/PersonalJobs/UserJob.cs
?? backend/JobPilot.Infrastructure/Matching/AnalysisValidator.cs
?? backend/JobPilot.Infrastructure/Matching/MatchingBudget.cs
?? backend/JobPilot.Infrastructure/Matching/MatchingStore.cs
?? backend/JobPilot.Infrastructure/Matching/MatchingWorker.cs
?? backend/JobPilot.Infrastructure/Matching/SemanticClient.cs
?? backend/JobPilot.Infrastructure/Matching/SemanticInput.cs
?? backend/JobPilot.Infrastructure/PersonalJobs/PersonalJobStore.cs
?? backend/JobPilot.Migrations.PostgreSql/Migrations/20261215012326_AddPersonalJobs.Designer.cs
?? backend/JobPilot.Migrations.PostgreSql/Migrations/20261215012326_AddPersonalJobs.cs
?? backend/JobPilot.Migrations.PostgreSql/Migrations/20261215062042_AddPersonalMatching.Designer.cs
?? backend/JobPilot.Migrations.PostgreSql/Migrations/20261215062042_AddPersonalMatching.cs
?? backend/JobPilot.Migrations.Sqlite/Migrations/20261215012321_AddPersonalJobs.Designer.cs
?? backend/JobPilot.Migrations.Sqlite/Migrations/20261215012321_AddPersonalJobs.cs
?? backend/JobPilot.Migrations.Sqlite/Migrations/20261215062038_AddPersonalMatching.Designer.cs
?? backend/JobPilot.Migrations.Sqlite/Migrations/20261215062038_AddPersonalMatching.cs
?? backend/JobPilot.Tests/MatchingAcceptanceTests.cs
?? backend/JobPilot.Tests/MatchingClientTests.cs
?? backend/JobPilot.Tests/MatchingIntegrationTests.cs
?? backend/JobPilot.Tests/MatchingMigrationTests.cs
?? backend/JobPilot.Tests/MatchingPolicyTests.cs
?? backend/JobPilot.Tests/MatchingPromptTests.cs
?? backend/JobPilot.Tests/PersonalJobMigrationTests.cs
?? backend/JobPilot.Tests/PersonalJobTests.cs
?? backend/JobPilot.Tests/SemanticReliabilityTests.cs
?? docs/api/phase-3c-job-explorer-frontend.md
?? docs/api/phase-4-personal-job-management-contract.md
?? docs/api/phase-4c-personal-job-management-frontend.md
?? docs/api/phase-5-personal-matching-contract.md
?? docs/api/phase-5c-personal-matching-frontend.md
?? docs/architecture/phase-4-personal-job-management.md
?? docs/architecture/phase-5-personal-matching.md
?? docs/development/explorer-desktop.png
?? docs/development/explorer-drawer.png
?? docs/development/explorer-laptop.png
?? docs/development/explorer-mobile-detail.png
?? docs/development/explorer-mobile.png
?? docs/development/matching-desktop.png
?? docs/development/matching-list.png
?? docs/development/matching-live-detail.png
?? docs/development/matching-live-list.png
?? docs/development/matching-mobile.png
?? docs/development/matching-rule.png
?? docs/development/matching-running.png
?? docs/development/personal-desktop.png
?? docs/development/personal-dialog.png
?? docs/development/personal-laptop.png
?? docs/development/personal-list.png
?? docs/development/personal-mobile.png
?? docs/development/personal-saved.png
?? docs/development/phase-3-acceptance.md
?? docs/development/phase-4-acceptance.md
?? docs/development/phase-5-acceptance.md
?? docs/development/phase-5-checkpoint.md
?? docs/development/phase-5b-backend.md
?? frontend/src/jobs/components/ActiveFilters.tsx
?? frontend/src/jobs/components/Badges.tsx
?? frontend/src/jobs/components/FilterDrawer.tsx
?? frontend/src/jobs/components/FilterMenu.tsx
?? frontend/src/jobs/components/JobCard.tsx
?? frontend/src/jobs/components/JobDetailPanel.tsx
?? frontend/src/jobs/components/Pagination.tsx
?? frontend/src/jobs/components/QuickFilters.tsx
?? frontend/src/jobs/components/SalaryFields.tsx
?? frontend/src/jobs/components/SearchBar.tsx
?? frontend/src/jobs/errors.ts
?? frontend/src/jobs/format.ts
?? frontend/src/jobs/query.test.ts
?? frontend/src/jobs/query.ts
?? frontend/src/jobs/useIsDesktop.ts
?? frontend/src/jobs/useRequest.ts
?? frontend/src/matching/components/MatchBadges.tsx
?? frontend/src/matching/components/RecommendationCard.tsx
?? frontend/src/matching/components/RecommendationPanel.tsx
?? frontend/src/matching/components/RunPanel.tsx
?? frontend/src/matching/errors.ts
?? frontend/src/matching/format.ts
?? frontend/src/matching/matching.test.ts
?? frontend/src/matching/query.ts
?? frontend/src/matching/useMatchingRun.ts
?? frontend/src/myJobs/PersonalJobsContext.tsx
?? frontend/src/myJobs/components/ApplicationSection.tsx
?? frontend/src/myJobs/components/InterviewDialog.tsx
?? frontend/src/myJobs/components/InterviewsSection.tsx
?? frontend/src/myJobs/components/MyJobRow.tsx
?? frontend/src/myJobs/components/NotesEditor.tsx
?? frontend/src/myJobs/components/PersonalActions.tsx
?? frontend/src/myJobs/components/PersonalJobPanel.tsx
?? frontend/src/myJobs/components/StatusBadges.tsx
?? frontend/src/myJobs/components/SummaryCards.tsx
?? frontend/src/myJobs/datetime.ts
?? frontend/src/myJobs/errors.ts
?? frontend/src/myJobs/format.ts
?? frontend/src/myJobs/query.test.ts
?? frontend/src/myJobs/query.ts
?? frontend/src/myJobs/useMutation.ts
?? frontend/src/pages/JobExplorerPage.test.tsx
?? frontend/src/pages/JobExplorerPage.tsx
?? frontend/src/pages/JobExplorerPersonal.test.tsx
?? frontend/src/pages/MyJobsPage.test.tsx
?? frontend/src/pages/MyJobsPage.tsx
?? frontend/src/pages/RecommendationsPage.test.tsx
?? frontend/src/pages/RecommendationsPage.tsx
?? frontend/src/services/jobs.ts
?? frontend/src/services/matching.ts
?? frontend/src/services/myJobs.ts
?? frontend/src/test/matchingFixtures.ts
?? frontend/src/test/personalFixtures.ts
?? frontend/src/types/jobs.ts
?? frontend/src/types/matching.ts
?? frontend/src/types/myJobs.ts
```

</details>
