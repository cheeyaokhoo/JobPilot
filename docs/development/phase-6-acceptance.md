# Phase 6 acceptance • Final retest • 16 December 2026

**Phase 6 COMPLETE for SQLite development. Production BLOCKED.** PostgreSQL runtime NOT RUN. No Phase 7 work.

## Final D01–D13 verdicts

| ID | Result | Evidence |
|---|---|---|
| D01 | PASS | Authenticated real UI and API completion |
| D02 | PASS | Corrected live Matrix, both elements |
| D03 | PASS | Prior standalone live geometry plus current application polyline |
| D04 | PASS | Fresh application commute estimate |
| D05 | PASS | One authenticated Dynamic Maps instance, tiles loaded |
| D06 | PASS | Progressive route drawn to completion |
| D07 | PASS | Replay on the same map, no extra provider dispatch |
| D08 | PASS | Overlay and listener cleanup, dialog removed, keyboard focus restored |
| D09 | PASS | Owner and transient-data regressions, committed debits and hard dispatch cap |
| D10 | PASS | Visible native logo, terms and application attribution |
| D11 | PASS | Verified backup, migration, historical hashes and startup |
| D12 | PASS | 602 backend + 397 frontend, 999 passed, zero failed or skipped |
| D13 | PASS | Updated acceptance report and project records |

One final round passed the .NET solution build (zero warnings and errors), TypeScript, Vite, transitive NuGet audit for seven projects and npm audit (zero known vulnerabilities). Both explicit provider snapshot checks matched. Git whitespace checks passed. Vite still flags chunks over 500 kB and EF tools 10.0.12 trail runtime 10.0.16. Physical devices and screen readers were not tested. Production requires PostgreSQL, deployment-specific regression, restricted keys, quota controls and privacy checks. Paid defaults remain disabled. No credentials, branch or staged changes were made.

## Live retest

This checkpoint supersedes the initial acceptance below. The owner corrected the ignored frontend/.env.local file. The effective key was present with no leading, trailing or internal whitespace. The existing helper trims padding and treats whitespace-only as missing. The existing availability test now also checks padding and preserves internal spaces. No production credential code changed. Fresh Vite served http://localhost:5173. Four targeted backend tests (Matrix and SQLite migration) and two targeted frontend checks (key and focus) passed. The previous 602 + 397 baseline was reused.

### Approved and dispatched ledger

| Operation | Approved and used | Billable Matrix elements | Maximum USD |
|---|---:|---:|---:|
| Compute Route Matrix Pro | 1 | 2 | 0.020 |
| Geocoding Essentials | 2 | 0 | 0.010 |
| Text Search Essentials IDs Only | 2 | 0 | 0 |
| Place Details Pro | 2 | 0 | 0.034 |
| Compute Routes Pro | 2 | 0 | 0.020 |
| Dynamic Maps | 1 load | 0 | 0.007 |

Nine server dispatches, all HTTP 200, plus one browser map. Four internal routing units. No retries, separate detailed route call, live AI or discovery. [Google list prices](https://developers.google.com/maps/billing-and-pricing/pricing) and [traffic tier](https://developers.google.com/maps/documentation/routes/usage-and-billing) checked on 16 December. The approved USD 0.091 before-tax ceiling includes both fresh application operations. Cumulative Phase 6 upper estimate USD 0.290 including earlier USD 0.199. No invoice access.

The corrected distanceMatrix endpoint returned exactly two valid rows for KL Sentral to Petronas Towers and National Mosque. The disposable transport substituted the previously confirmed public coordinates only for this direct provider check. It verified DRIVE, TRAFFIC_AWARE and the next Malaysia weekday at 08:00. Origin index 0, destination indexes 0 and 1, successful conditions, valid status and positive duration and distance passed the production parser. No paid coordinate discovery.

The disposable API used the protected public landmark and synthetic Menara Kuala Lumpur workplace. The actual browser estimate and preview each resolved both locations and returned HTTP 200 with no-store. Progress GETs remained operational. CommuteResults showed Stale. Schema inspection and regression tests confirmed no persisted measurements, geometry or GET replay. No raw provider content or map screenshots were retained.

One guarded Google map loaded tiles without InvalidKey or Maps authentication errors. The browser exposed both markers, real route drawing, duration, distance, 08:00 departure, confirmed workplace, visible Google logo, terms and text credit. Temporary event-only instrumentation observed one constructor, two drawing starts and completions, four overlay detachments and listener cleanup. Replay reused the map and geometry. The same dialog fit 390 × 844. After viewport reset, pointer automation could not locate the Close target. Activating Close with Enter removed the dialog and map and restored focus to View commute route. No second map was loaded.

An additional local preview POST appeared in the disposable ledger about 70 seconds after the successful preview began. Its initiator could not be established. The worker reserved a Search unit, then the transport cap rejected dispatch. The run ended Failed despite the HTTP 200 completion envelope. No extra provider request, retry, measurement or map load resulted. Keep this observation separate from the successful replay and its offline single-request regression. The temporary tab was absent on resumption. The disposable servers, database, transport and instrumentation were removed.

## Actual SQLite upgrade

Verified exclusive access to the database and sidecars (empty WAL). SQLite online backup and deterministic SHA-256 fingerprints of sorted typed rows and column names for all 24 existing business tables were verified against the original. The manifest contains counts and full migration history.

- Backup: D:\1)Job\JobPilot-backups\phase6-pre-migration\20261216-1852\jobpilot.db
- Manifest: historical.json beside the backup
- Backup SHA-256: 2DF424DAACEF49777BC900F5DB02A1B65A0035778F3D7431D1B6669C448F7683
- Target: backend/JobPilot.API/App_Data/jobpilot.db

After rehearsal on a backup copy and a fresh unchanged-data and exclusive access check, only 20261215182245_AddCommuteIntelligence was applied. History advanced from 11 to 12. Integrity and foreign keys passed before, after rehearsal, after migration and after API startup. All historical fingerprints matched, including 130 jobs, 219 listings, 14 discovery runs, 8 sources and 2 roles. No users, personal records or matching records were introduced. Verified five empty tables (CommuteResults, CommuteRuns, CompanyLocationResearch, JobWorkplaceLocations and UserCommuteSettings), primary keys, foreign key relationships and four commute indexes. The actual development API returned ok from /api/v1/health and was stopped.

## Initial acceptance • Historical evidence only

**SQLite development PARTIAL. Production BLOCKED.** This was the initial result before retesting. Live Matrix failed, the browser warned about the key, and focus restoration failed live. No further paid attempts were made after the respective limits. No Phase 7 work.

## Scope and evidence

The baseline ran both complete suites in this task. Backend 602 and frontend 396 passed, 998 total, no failures or skips. Solution build, TypeScript and production build passed. The backend fixture uses disposable SQLite and deterministic provider responses. Frontend fixtures exercise completion parsing, precision-5 decoding, text-only fallback, disabled states, StrictMode, animation, cleanup and storage. Backend tests cover CSRF and owner isolation, batch and single jobs, cancellation, version invalidation, duplicate admission, budget limits, no GET replay and migration rehearsal. Live browser integration used the actual frontend and a temporary local API copy with a synthetic user and job, disabled logging, a separate SQLite file and guarded transport. No live screenshots retained.

## Live ledger

The initial USD 0.069 proposal omitted the prerequisite estimate. CommuteInformation requires it before preview. Both operations independently resolve locations and do not reuse earlier results. The owner approved increasing the ceiling to USD 0.101 before tax. Pricing checked 16 December against [global pricing](https://developers.google.com/maps/billing-and-pricing/pricing) and [Routes billing](https://developers.google.com/maps/documentation/routes/usage-and-billing). Counts exclude localhost requests and individual browser asset fetches.

| Operation | Server requests | Internal routing units | Upper USD | Evidence |
|---|---:|---:|---:|---|
| Direct Matrix Pro | 1 | 2 | 0.020 | HTTP 404. Count both attempted elements |
| Direct Compute Routes Pro overview | 1 | 1 | 0.010 | HTTP 200, valid geometry and direction |
| Geocoding Essentials | 2 | 0 | 0.010 | Both HTTP 200 |
| Text Search Essentials IDs Only | 2 | 0 | 0 | Both HTTP 200 |
| Details Pro | 2 | 0 | 0.034 | Both HTTP 200 |
| Ordinary Compute Routes Pro | 1 | 1 | 0.010 | HTTP 200 |
| Preview Compute Routes Pro | 1 | 1 | 0.010 | HTTP 200 |
| Dynamic Maps | 0 | 0 | 0.007 | One browser map attempt |
| Total | 10 | 5 | 0.101 | No automatic retries |

Maximum estimate counts the failed Matrix attempt and the browser attempt conservatively. No billing records were accessed. Prior Phase 6B usage remains separate (15 requests, one route unit, USD 0.098 maximum). Combined upper estimate USD 0.199. No exploratory provider lookups, live discovery, AI matching or DeepSeek. No prior authorization reused.

The direct fixture replaced waypoints in memory using published coordinates for [KL Sentral](https://en.wikipedia.org/wiki/Kuala_Lumpur_Sentral_station), [Petronas Towers](https://en.wikipedia.org/wiki/Petronas_Towers) and [National Mosque](https://en.wikipedia.org/wiki/National_Mosque_of_Malaysia). No production coordinate override. Both requests used DRIVE, TRAFFIC_AWARE and the next Malaysian weekday at 08:00. The detailed request used OVERVIEW, ENCODED_POLYLINE and duration, distance, encodedPolyline and fallbackInfo only. The adapter accepted positive measurements and bounded precision-5 geometry. An independent decoder checked the direction against the first two public locations within 0.006 degrees per axis. No Matrix rows were available to verify.

The Matrix adapter incorrectly reused the directions URL. Google specifies [distanceMatrix/v2:computeRouteMatrix](https://developers.google.com/maps/documentation/routes/reference/rest/v2/TopLevel/computeRouteMatrix). Strengthening the existing batch test to assert the exact URL reproduced the defect. It passed after the URL correction. Live retest requires new authorization.

In the browser at localhost:5173 the disposable user saved KL Sentral as a public landmark and opened a synthetic explicit Menara Kuala Lumpur workplace. Origin validation ran inside each calculation. One estimate POST and one preview POST returned 200 with no-store. Each sent exactly one search, details, geocode and route in that order. Separate database reads verified committed debits before dispatch. Both runs succeeded. Progress GET returned operational state. The disposable tables contained run status, attempt metadata, one commute state, one workplace metadata row and no company research. No persisted route fields. Offline tests verify browser storage and GET boundaries. No forensic browser storage inspection was performed live.

The dialog displayed the estimate, departure, confirmed workplace, direction and Google Maps text credit. A map region and both markers appeared. Replay transitioned from enabled to disabled and back with a single map region and no additional server request. Google emitted [InvalidKey](https://developers.google.com/maps/documentation/javascript/error-messages#invalid-key) and a legacy Marker deprecation warning. Basemap tiles, native attribution, continuous visual progression and map object identity were not conclusively verified. No second map was opened. Closing removed the map region but focus went to the document body. A new pointer regression without pre-focusing the trigger failed, then passed after restoring focus from the owning component after close. No live recheck. Overlay and listener disposal and one constructor call are supported by offline tests.

## Migration and safety

The required live gate failed. Actual backup and migration NOT RUN, backup path none. Read-only inspection of backend/JobPilot.API/App_Data/jobpilot.db confirmed 11 migrations ending at 20261215062038_AddPersonalMatching, 130 jobs, 219 listings and zero users. The pending SQLite migration is 20261215182245_AddCommuteIntelligence. Main, WAL and SHM SHA-256 values remained identical to the recorded baseline. No actual migration integrity or startup claim. No permanent fixtures. Future migration requires verified live acceptance, a fresh writer check, verified backup, historical fingerprints, integrity and foreign-key checks.

The disposable account was signed out, tab closed, test servers stopped and temporary fixture, ledger and SQLite files removed. The ignored frontend/.env.local was preserved. Preview, Maps, AI matching and discovery scheduler defaults are disabled. Credentials were neither printed nor changed. No Git staging, commits, push or branch changes. Existing work preserved on master 4332f5d.

## Initial verification and acceptance

602 backend and 397 frontend tests passed, 999 total, zero failures or skips. Backend build had zero warnings or errors. TypeScript and production build passed with the Vite chunk warning above 500 kB. NuGet including transitives across seven projects and npm audit found zero known vulnerabilities. SQLite fresh and Phase 5 upgrade fixtures passed. Both EF model checks matched. EF tools 10.0.12 trail runtime 10.0.16. Node 24.8.0 retains the previously documented dependency version caveat. Git whitespace checks passed. AGENTS.md now defines targeted work between full baseline and closeout rounds.

| ID | Verdict | Basis |
|---|---|---|
| D01 | PASS | Real signed-in frontend and API, single preview POST |
| D02 | FAIL | Matrix 404, offline URL correction only |
| D03 | PASS | Live decoded geometry, bounds and direction |
| D04 | PASS | Real estimate and preview for synthetic job |
| D05 | PARTIAL | One map attempt, InvalidKey warning |
| D06 | PARTIAL | Markers and changing draw state, visual path incomplete as evidence |
| D07 | PARTIAL | No new route request, exact map constructor count verified offline only |
| D08 | PARTIAL | Map removed, focus fix offline only, listener cleanup tested offline |
| D09 | PASS | Committed reservations, ownership and privacy checks across live and offline tests |
| D10 | PARTIAL | Text credit present, native map attribution unconfirmed |
| D11 | NOT RUN | Conditional approval withheld by failed live prerequisites |
| D12 | PASS | Final unified regression |
| D13 | PASS | Consolidated evidence and project documents updated |

Next gates are a separately authorized Matrix check and a browser check with a valid referrer-restricted key, followed by the conditional migration process. Production remains blocked on PostgreSQL runtime and deployment-specific regression, key restrictions, quotas, attribution, privacy, logging controls and single-instance coordination. Physical device and screen-reader testing not performed. Persistent commute sorting, automatic calculation and company research remain deferred.
