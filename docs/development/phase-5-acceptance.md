# Phase 5 • Personal Matching final acceptance

15 December 2026 · master at 4332f5d · SQLite development **PASS**

Phase 5D and Phase 5 have passed the development gates. Phase 6 can be planned separately. Production remains blocked pending PostgreSQL runtime verification. This report supersedes the pending approvals in the [checkpoint](phase-5-checkpoint.md), which retains the complete fixture texts, historical migration list and test ledger.

## Approved live batch

Chrome submitted Generate matches once to the disposable API using a synthetic account and five synthetic jobs. Initial setup encountered an absent Identity role before any run existed. Provisioning the roles before seeding corrected the disposable fixture. There was no failed live attempt.

The actual worker, SemanticClient, semantic-3 prompt (cache revision 3), validator, policy and database publication path ran with an isolated transport guard. The credential was available through .NET User Secrets. Only the synthetic profile, prepared job fields and fresh opaque references entered the user message. No private user data, account identifiers, application history or notes were sent. The transport compared every serialized item to an allowlist. A separate context saw the committed five-job, one-request reservation before sending. Test allowances were five analyses per user and globally, one request, one worker, no retries or redirects, with a single-use dispatch marker.

- One POST to https://api.deepseek.com/chat/completions using deepseek-flash, JSON object output and thinking disabled. Two ASCII messages plus 384 framing allowance gave a conservative bound of 3,250 against 4,096. Output cap 2,048.
- HTTP 200, finish reason **stop**, role **assistant**. Usage **778 input + 681 output = 1,459 tokens**. One successful attempt in the ledger, zero retries, no remaining test capacity.
- All five references occurred exactly once. Five accepted, zero rejected, missing, duplicate or unexpected items. No validation diagnostics. All five persisted as Hybrid. No new inference for browser reads.
- Profile included Junior Software Engineer and Backend Developer with C#, ASP.NET Core, SQL Server and REST API development. No experience, salary bounds, location, employment or work preferences. No candidate years inferred.

| Job in browser order | Rule role / skill | AI role / skill / experience | Match | Coverage | Ranking | UI |
|---|---|---|---:|---:|---:|---:|
| Junior .NET Backend Developer | 100 / 71.43 | 84 / 90 / null | 86.13 | 55% | 66.75 | 86 |
| Senior .NET Backend Developer | 100 / 83.33 | 68 / 88 / null | 83.71 | 55% | 64.87 | 84 |
| Java Backend Developer | 100 / 50 | 76 / 12 / null | 53.75 | 55% | 41.65 | 54 |
| React Frontend Developer | 0 / 33.33 | 18 / 12 / null | 16.11 | 55% | 12.48 | 16 |
| Sales Executive | 0 / unknown | 8 / 0 / null | 2.18 | 55% | 1.69 | 2 |

Independently recalculated all five stored scores to within 0.0000001. For shared evidence each dimension uses 40% rules and 60% AI. Sales uses AI skill 0 alone because the rule skill is unknown. Known weights total 55, so Match = (25 × role + 30 × skill) / 55 and Ranking = Match × 0.775. Chrome showed each returned summary, rounded score, 55% coverage and AI-assisted analysis. Detail API values matched persistence. [Live list](matching-live-list.png) · [Live detail](matching-live-detail.png)

### Semantic assessment

1. Junior .NET matched all four core skills. Docker and Azure DevOps were explicitly preferred and unevidenced. The rule engine keeps half weight for preferred qualifications and full weight otherwise.
2. Senior .NET identified C# and ASP.NET Core and flagged the seven-year requirement as unverified. It also listed REST and SQL Server, both in the profile but absent from this job text. This overstates the explicit overlap.
3. Java identified REST overlap and missing Java and Spring Boot. Related .NET and database skills did not establish Java proficiency.
4. React identified transferable API work and missing React and TypeScript. No inferred frontend proficiency.
5. Sales scored very low and showed no matched skills. The extractor retained the title but no duties. The related REST label has little support, and the numeric zero raises coverage above the rule-only threshold.

Overall ordering and independent scores are plausible. The two imprecise labels limit confidence in explanations. Review evidence grounding on a broader set before relying on model-generated labels. No score tuning or validator changes. This small sample cannot establish general accuracy.

## Offline integration and corrections

The baseline was an already dirty workspace with existing Phase 3–5 modules, docs, migrations and UI changes. Nothing was staged or discarded. The accepted baseline was 528 backend and 291 frontend cases. The initial backend console summary was truncated. Final counts include 13 added backend cases and two frontend cases.

| Synthetic RuleOnly scenario | Match | Coverage | Ranking |
|---|---:|---:|---:|
| Junior .NET |84.42|55%|65.42|
| Senior .NET |90.91|55%|70.45|
| Java |72.73|55%|56.36|
| React |18.18|55%|14.09|
| Sales, production operator, ambiguous associate (three cases) |0|25%|0|
| Required C# and SQL Server, preferred tools |81.82|55%|63.41|
| Related PostgreSQL and MySQL |86.36|55%|66.93|
| Duplicate C# and equivalent REST requirements |100|55%|77.50|

The senior role outranked junior under rules with no candidate years. The live model reversed that order. The 50% evidence threshold withheld the three sparse rule results. Existing policy tests cover pay periods, uncertain salary, active/candidate status, eligible destinations, ignored and applied exclusions, saved and corrected records. No approved product weights or filters changed.

- [RuleOnly browser](matching-rule.png) verified missing profile, creation, progress, 51 scored and 30 published with an enlarged test target, ordering, filters, pagination, reload, unknown evidence, save/unsave, ignore, apply, My Jobs and stale results after profile edits. No automatic matching. No external links opened.
- [Fake Hybrid](matching-desktop.png) used two batches of five. Eight valid results persisted and two invalid experience scores fell back to rules. Both attempts stayed charged. Refresh reused eight analyses. This was separate from the live test.
- [Cancellation](matching-running.png) covered queueing, leaving and returning, in-flight and between-batch stops. Queued cancellation completed when the busy worker became available, without a debit. Running cancellation and restart retained the reservation and previous results. Terminal repeat returned 409. Polling stopped. Stale publication, Malaysia midnight, concurrent capacity, partial failures, seven-day expiry and cache invalidation were tested. Defaults remain 40 analyses per user, 400 global, 80 requests per day, 40 shortlisted, target 20, five per batch, two workers and 30-minute cooldown.
- Anonymous 401, invalid CSRF 400 and private no-store protections verified. Another user and Admin received 404 for the owner's run, recommendation and cancel action. A delayed detail response released after account switching did not expose old results. Injection and sensitive-content tests passed. Heuristic filtering cannot guarantee privacy for arbitrary text.
- [Mobile list](matching-list.png) and [detail](matching-mobile.png) tested in Chrome alongside 1024 and 1440 px views. No sampled horizontal overflow. Back restored 600 px scroll and Forward reopened detail. Tab navigation, focus return, modal labeling, status regions, blocked-network retry and cooldown checked. No physical device, screen reader, exhaustive keyboard audit or formal layout-shift measurement.
- Two mutation-time tests failed before correction and passed after changing only reload listeners in SearchProfilePage and GenerateInvitationDialog to layout effects. The four accepted Phase 5C fixes remain. RecommendationCard and RecommendationPanel select contextual feedback in PersonalActions. App lazy-loads Admin and Search Profile behind existing guards with loading and failure UI. Entry JS fell from 522.52 to 486.73 kB (143.98 gzip). No warning threshold change.

## Actual development migration

Approval B followed successful live verification. Main, WAL and SHM hashes matched the checkpoint. No active API writer was found. Exclusive handles covered all three files together. Preserved the main file and committed WAL under `D:\1)Job\JobPilot-backups\phase5-pre-migration\20261215-213600` with historical.json. Both backup hashes matched before migration and after cleanup. A working copy passed integrity and foreign-key checks with the original ten migrations ending at 20261215012321_AddPersonalJobs.

Applied only **20261215062038_AddPersonalMatching** to `backend/JobPilot.API/App_Data/jobpilot.db`. History 10 → 11, tables 24 → 26. All 22 original non-EF fingerprints matched, including 130 jobs, 219 listings, 14 discovery runs, 8 sources and 2 roles. No users or personal fixtures added. MatchingRuns and JobMatchResults were empty with owner, job and run foreign keys and expected unique indexes. The actual development API started on HTTPS with AI and scheduling disabled. Anonymous recommendations returned 401 and private no-store. Stopped the API and repeated integrity, foreign-key, history, empty-table and fingerprint checks successfully. No restore performed.

## Final verification and verdicts

| Area | Verdict | Evidence |
|---|---|---|
| Backend regression | PASS | Restore, build zero warnings/errors, 541 passed, zero failed/skipped. No vulnerable direct or transitive packages reported for seven projects. |
| Frontend regression | PASS | TypeScript, Vite and 293 tests in 15 files. Five consecutive normal and two concurrent suites passed at checkpoint. One later interrupted console result was unavailable. Recorded checkpoint repeat and post-migration run both passed. No lint script. |
| RuleOnly end-to-end integration | PASS | Authenticated API and browser |
| Hybrid end-to-end integration | PASS | Fake and live worker-to-browser paths |
| Live semantic matching | PASS | Single bounded request |
| Multi-job batch analysis | PASS | Five unique correlated items |
| Matching quality | PASS | Plausible sample ordering with label limitations above |
| Cancellation and recovery | PASS | No stale publication or refunded attempts |
| Budget enforcement | PASS | Reservations, limits, failures and midnight |
| Cache and cooldown | PASS | Reuse, expiry and invalidation |
| Privacy and user isolation | PASS | Tested cases only |
| Frontend race corrections | PASS | Two reproduced and corrected |
| Responsive design | PASS | Three sampled widths |
| Accessibility | PARTIAL | Manual and automated checks only |
| SQLite migration | PASS | Disposable and actual |
| Actual development API startup | PASS | HTTPS 401 and clean recheck |
| PostgreSQL runtime | NOT RUN | Both model snapshots clean. Generated PostgreSQL SQL reviewed for timestamps, indexes and constraints. Runtime migration, isolation and concurrency still required. |
| Phase 5D overall | PASS | SQLite development |
| Phase 5 overall | PASS | SQLite development |
| Phase 6 readiness | PASS | Ready for separate authorization, not started |
| Production deployment readiness | FAIL | Blocked on PostgreSQL runtime verification |

EF CLI 10.0.12 warns that runtime 10.0.16 is newer. Node 24.8.0 is below some test dependencies' declared version. Neither blocked these runs. Git whitespace checks covered tracked changes and new text files.

Changes include MatchingAcceptanceTests and MatchingIntegrationTests, the frontend components above and their AdminDashboardPage, SearchProfilePage and RecommendationsPage tests, the checkpoint and final reports, seven matching screenshots, project status, changelog and README. No new production API contract or schema beyond applying the existing migration. Temporary hosts, synthetic databases, browser profiles and public certificate copies were removed. User Secrets unchanged. AI and discovery scheduling remain disabled in checked-in settings. No staging, commits, pushes or Phase 6 work.
