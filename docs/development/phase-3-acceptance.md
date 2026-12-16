# Phase 3 acceptance · 2026-12-15

**PASS for single-instance SQLite development.** Proceed to Phase 4 Personal Job Management. Production deployment remains blocked.

Baseline master 4332f5d. Seven modified files and six untracked entries including the frontend jobs directory were present before acceptance. No staged files. The status overview still called Phase 3C future work although the table and implementation showed it complete. Updated the overview and next action.

| Area | Verdict | Evidence |
| --- | --- | --- |
| Backend | PASS | Restore and full build, zero warnings/errors, 447 passed, zero failed/skipped. Direct and transitive NuGet audit clear for all seven projects. Both provider models have no pending changes. |
| Frontend | PASS | Existing installed dependencies and lockfile retained. TypeScript no-emit and Vite production build passed. Vitest 177 passed across 10 files including 15 new cases. |
| Lint | NOT RUN | No configured lint script. |
| Contract | PASS | Development OpenAPI checked against TypeScript for 19 query names, response fields, nullable data, PascalCase enums and pagination. Default requests omit query keys. CSV categories use OR, separate categories AND. Validation and error handling covered in API and component tests. |
| Real integration | PASS | Headless Chrome, Vite, HTTPS API, disposable SQLite copy with one temporary account. Anonymous protected page redirected, three APIs returned 401. Login, detail, refresh, invalid and missing IDs, logout and cookie removal followed by search redirected correctly where applicable. |
| Browsing | PASS | Integrity check OK. 130 jobs and 219 listings. Independent SQL over deadlines, verification and fresh search leads matched all 30 default IDs at test time, 19 Active and 11 Candidate. No fixed count requirement. Backend tests compare users with different profile conditions and exact multi-page totals. |
| Search and controls | PASS | Compared rendered IDs in order with API results for page 2, size 50, six sorts, C# (1), C++ (0), .NET (1), Node.js (2), empty results, engineer in Kuala Lumpur (8), chip removal and Clear all. Full-time (29) plus MYR 4000 monthly minimum (2), then explicit undisclosed inclusion (9). Cards distinguish Found from Published. |
| Coordination | PASS | Deliberately delayed list and detail component responses could not overwrite newer results. Component tests cover page reset, retry and errors. Initial development requests repeated on mount then settled without loading every detail. |
| Evidence and safety | PASS | Controlled backend and frontend tests cover six lifecycle states, five salary qualities, inclusive overlap, cached pay, missing bounds and distinct periods. Script text stayed inert in React. Real Candidate link matched the API including URL parameters, displayed an unverified warning and used _blank with noopener noreferrer. No application link followed. |
| Responsive and accessibility checks | PASS | Chrome screenshots and document widths checked at 1440, 1024 and 390. No horizontal overflow or visibly overlapping controls observed. Drawer kept focus over 50 Tabs, showed a focus ring and restored the focused trigger on Escape. Labels and text badges reviewed. Existing invitation and authentication suites passed. No physical device or screen reader certification. |
| Environment | PASS | Reproduced self-signed certificate 502 with system CA mode. Verified public certificate fingerprint against the trusted server. Process-scoped NODE_EXTRA_CA_CERTS alone worked. See [setup](../../README.md). |
| PostgreSQL runtime | NOT RUN | No authorized disposable server. |
| Production readiness | FAIL | PostgreSQL runtime, production-scale queries and long-duration scheduler operation still require verification. |

## Corrections and cleanup

A reserved filter-options detail ID returned an options document and blanked the UI. The client now rejects malformed UUIDs before routing. Retested malformed paths and a valid nonexistent UUID. Mobile Back → Forward → Back to results lost the list position. Retaining the originating entry restored 1748 px on both returns with the Active filter unchanged. Both defects have regression tests.

Stopped both servers and removed session-owned browser profiles, scratch copy, temporary account, scripts, public certificate and empty startup-test database. Original database, WAL and SHM SHA-256 hashes matched before and after. Older unrelated temp files were left alone. No discovery, scheduler activation, third-party job services, schema changes or Git staging. Node 24.8.0 is below the installed jsdom and w3c-xmlserializer Node 24 minimum of 24.15.0. EF tools 10.0.12 trail runtime 10.0.16. Align tooling separately.

[Desktop](explorer-desktop.png) · [Laptop](explorer-laptop.png) · [Mobile results](explorer-mobile.png) · [Mobile detail](explorer-mobile-detail.png) · [Filters](explorer-drawer.png)
