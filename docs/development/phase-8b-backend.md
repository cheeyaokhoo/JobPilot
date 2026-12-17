# Phase 8B • Daily Digest backend verification

17 December 2026, master 7b31b07 plus existing unstaged Phase 7 work. **Backend offline PASS.** [Architecture](../architecture/phase-8-daily-digest.md) and [Phase 8C API handoff](../api/phase-8-daily-digest-contract.md).

## Delivered behavior

The independent scheduler defaults off. Users opt in via settings. First enablement wakes the background service in the weekday preparation window when the operator switch is on. Malaysia preparation starts at 07:45. Publication waits until 08:00. Catch-up starts before 18:00 only and never replays missed dates. Recovery rechecks same-day drafts and permits one bounded retry. One process and sequential preparation limit throughput. A busy scan can delay publication or miss a late opt-in. No exact delivery-time guarantee.

Selection prioritizes first discovery after the prior successful cutoff, initially seven days. Only each owner's published items in the preceding 29 local dates are excluded. Day 30 returns. The shared Phase 5 pipeline ranks a maximum of 20 with up to 40 prepared picks. Phase 5 cache hits, shared AI reservations, existing retry rules and RuleOnly fallback preserve manual Recommendations. Digest reads do not update manual scores. Settings have a dedicated fourth table to preserve Identity and profile contracts. The existing Search Profile validator moved into Application for reuse. Matching snapshots use validated Assessment JSON. Current job and review state remain live.

GET settings, PUT settings, GET today, GET history and GET detail are authenticated and owner-scoped. PUT rejects unknown fields, including caller-supplied user IDs. The existing manual commute POST accepts Digest membership and optional single-job selection. It uses Phase 6 guards, accounting and transient estimates. No automatic commute, company investigation, notification or new personal-action routes.

## Evidence

| Verification | Result |
|---|---|
| Targeted matching, commute and discovery scheduler baseline | PASS 149 passed |
| Solution build without restore | PASS zero warnings and errors |
| Complete backend suite | PASS 635 passed, zero failed, zero skipped, 17 above the Phase 7 baseline |
| Transitive NuGet vulnerability audit | PASS no vulnerable packages reported in seven projects |
| Fresh SQLite and upgrade from Phase 7 | PASS |
| SQLite and PostgreSQL EF snapshots | PASS no pending model changes |
| PostgreSQL migration SQL | PASS four tables and commit generated |
| PostgreSQL runtime | NOT RUN |
| Live AI, Google Maps, company investigation and discovery | NOT RUN |
| Frontend tests and build | NOT RUN backend package only |
| Git whitespace | PASS |

Focused regressions exercised controlled Malaysia time boundaries, first-use wake with a paused fake model, repeated settings, concurrent ticks, lockout-independent profile validation, same-day recovery, failed item insertion rollback, publication delay, toggles, recency, history, ownership, reviewed state and live availability. Tests exercised cached and new Hybrid analysis, a competing manual run, budget depletion, payment failure and invalid output. Fake Maps tests covered owner and membership checks, ineligible jobs and single and batch calculation. Existing Phase 6 coverage verifies budgets and preview. A malformed settings request initially surfaced HTTP 500. The shared invalid-input handler now returns 400, verified by regression.

## Migration and isolation

- SQLite 20261217034127_AddDailyDigest. PostgreSQL 20261217034131_AddDailyDigest. Both add DigestPreferences, DailyDigests, DailyDigestItems and DailyDigestRuns. Runtime deployment requires the corresponding migration. No automatic migration. EF CLI 10.0.12 warned about runtime 10.0.16.
- A new disposable directory held a verified byte copy of the Phase 7 database with empty WAL. Explicit environment overrides and the startup guard checked the absolute path including a space. PRAGMA database_list confirmed the connected main file. All 34 historical business table fingerprints matched after upgrade and after API startup. Migration history advanced 13 to 14 only on the copy. The four new tables were empty. SQLite integrity returned ok and foreign-key checks returned zero violations. Unique rank, daily publication and restrictive job references were tested.
- The isolated API exposed four runtime OpenAPI paths with five operations. Anonymous today returned 401. Authenticated tests used disposable fixtures. Temporary API, logs and databases were removed.
- Development SQLite remained on 20261216160835_AddCompanyIntelligence. SHA-256 before and after was 202AA1D4DF11668FD5CAA846AA0B8EA5671C5F7587A9568171A00950856261B6. WAL stayed empty, SHM hash was unchanged, integrity ok and foreign-key checks clean. No provider activation, credential changes or frontend edits.

Ready for Phase 8C handoff against a migrated disposable database. Actual database migration, frontend integration, live providers and production deployment are outside this acceptance.
