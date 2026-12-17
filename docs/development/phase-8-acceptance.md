# Phase 8D Daily Digest acceptance · 17 December 2026

**Phase 8 — COMPLETE: SQLite Development Acceptance**

Offline implementation, controlled scheduler, browser generation and actual development migration PASS. Production deployment BLOCKED pending Phase 9 verification. This evidence covers the working tree on master at 7b31b07 including existing uncommitted changes.

| Check | Verdict | Evidence |
|---|---|---|
| D01 Timing | PASS | Malaysia clock, actual worker ticks and browser transition below |
| D02 Simulation | PASS | Migrated SQLite, 620 synthetic jobs, three profiles and 12 reports |
| D03 History | PASS | Published owner items only, day 29 excluded and day 30 eligible, empty and short reports, cutoff and carryover |
| D04 AI | PASS | Fake transport and shared Phase 5 cache, reservation, concurrency and fallback tests |
| D05 Settings | PASS | Valid and invalid profiles, repeated and concurrent opt-in, timing gates, changes before and after publication |
| D06 Recovery | PASS | Persisted-state recovery and transactional failure injection, single instance only |
| D07 Browser | PASS | One uninterrupted generation and two owner-specific reports verified in Chrome |
| D08 Integrations | PASS | Authenticated API fixtures, fake commute transport and retained 8C company navigation evidence |
| D09 Isolation and stability | PARTIAL | Routing fixed, obsolete unrouted HomePage removed. Intermittent company failure not reproduced |
| D10 Migration | PASS | Actual SQLite upgrade, independent backup and API checks passed |
| D11 Regression | PASS | Complete final suites, builds, audits and EF checks below |
| D12 Safety | PASS | Isolated fixture, blocked outbound transport, private reads and unchanged development checkpoint |

## Controlled schedule

DigestSimulationTests drives the same worker with three profiles differing in role, skill or salary. Each cell is new / additional. All times are Malaysian. Thursday had 30 new candidates, Friday introduced three including one saved, one ignored and one submitted by A. Saturday and Sunday each supplied one discovery. Fixture discovery timestamps gate admission without live crawling.

| December 2026 | A | B | C |
|---|---:|---:|---:|
| Thu 17 | 20 / 0 | 20 / 0 | 20 / 0 |
| Fri 18 | 1 / 19 | 3 / 17 | 3 / 17 |
| Sat 19 | none | none | none |
| Sun 20 | none | none | none |
| Mon 21 | 2 / 18 | 2 / 18 | 2 / 18 |
| Tue 22 | 1 / 19 | 1 / 19 | 1 / 19 |

Each owner received 80 distinct jobs, new ranks first. Saved stayed eligible. Overflow from Thursday appeared as additional picks. Monday 07:44 had no new runs, 07:45 added three, 07:59 still had no Monday reports and 08:00 published. Tuesday 17:59 caught Monday's 07:50 arrival. Duplicate ticks and Wednesday 18:00 added nothing. Manual result rows remained empty. Candidate and Active listings, expired, closed and unsuitable links, missing salary, company and commute data were represented across fixtures.

The initial window is (start minus seven days, start], then the prior published cutoff replaces the lower bound. Listing refresh does not change first discovery. Ranking retains the Phase 5 tie-break order. Before publication Candidates and fingerprint checks re-evaluate current eligibility, links and personal state. Only successful published items consume history. Prepared or failed attempts cannot exclude jobs.

## Settings, recovery and scoring

DigestTests exercises opt-in with a blocked fake provider, repeated requests, profile validation, weekend and cutoff deferral, delayed publication, competing ticks, disablement, re-enable and settings or profile invalidation. Completed editions stay accessible. Prepared work survived recovery before publication and published at 18:01, when new admission was closed. Historical unfinished work is interrupted without replay. A forced item-insert failure rolled back the publication. Recovery and retry are bounded to two attempts per date with a five-minute interval. Restart evidence uses recovery routines over persisted rows, without killing an OS process. No multi-instance or unattended production claim.

The shared shortlist excludes recent items first and prioritizes new candidates. Matching fixtures cover fingerprint-dependent reuse, expiry, profile changes, manual slot conflicts, per-user and global limits, request caps, competing reservations and retained debits across interruption. Disabled AI yields RuleOnly. Fake valid output supports Hybrid and mixed reports. Invalid output, HTTP 402 and exhausted allowance preserve rule results. Provider work precedes the publication transaction. Digest ledgers charge the same allowance without replacing manual Recommendations. No paid checks.

## Browser and privacy

An isolated Kestrel test host used a fresh migrated file under .d8, explicit SQLite environment overrides, absolute path guards and connected main verification via pragma_database_list. Only the fixture enabled Digest scheduling. Other provider calls were blocked and the outbound counter ended at zero. Runtime OpenAPI exposed four Digest paths, five operations and nullable nextCheckSeconds. The Vite proxy and Chrome used loopback.

A signed-in user enabled Digest at 07:44. Waiting returned 60 seconds. The same page observed Preparing then Ready without navigation or refresh. The browser compared each card link and rank against the API and SQLite. Logout from a selected job removed cards. Admin signed in at /daily-digest without a private query and saw Disabled. After opt-in the second observation timed out at 30 seconds, equal to the Waiting hint. Both reports were published in SQLite. Fresh sign-ins confirmed distinct IDs and all 20 ordered cards per owner. Only the first uninterrupted transition is claimed.

Unauthenticated reads, missing CSRF, supplied owner fields and cross-owner detail/history/settings were tested, including Admin. Direct signed-out deep links remain supported. Late results are ignored on unmount. GET does not generate. Application links retain safety checks and explanations render as text. Save leaves review unchanged, Ignore and Applied count, restore and corrected NotApplied reverse it. Rank and snapshot survive live changes including closure. Existing fake Maps coverage checks owner, membership, exclusions, single and batch debits. Measurements and geometry remain transient and do not rerank. Reused [8C](../api/phase-8c-daily-digest-frontend.md) layout, history and company return checks and [8B](phase-8b-backend.md) migration evidence.

## Unified verification

Baseline 635 backend and 492 frontend. Final dotnet build JobPilot.slnx --no-restore succeeded with zero warnings and errors. dotnet test backend/JobPilot.Tests --no-build passed 637, zero failed or skipped. The first frontend run found three account-switch mocks missing new homepage requests. Updated only those tests to cover the requests and assert the new landing page while retaining privacy assertions. Three focused passes, then npm test -- --maxWorkers=3 passed 493 across 22 files with zero failures or skips. Backend unchanged. Combined 1,130. Company heading focus and Back restoration already await asynchronous effects. Neither the targeted three-file run nor full runs reproduced that historical instability. No timeout changes.

npm run build passed TypeScript and Vite with a chunk above 500 kB. No lint script. npm audit and transitive NuGet audit found zero vulnerabilities. Both EF snapshots matched. PostgreSQL 20261217034131_AddDailyDigest SQL generated four tables and COMMIT. EF tools 10.0.12 warned about runtime 10.0.16. PostgreSQL runtime NOT RUN. Production requires provider-specific migration and runtime tests, deployment regression and operational checks of single-instance scheduling and recovery. Phase 9 not started.

## Authorized development migration · PASS

Target `D:\1)Job\JobPilot\backend\JobPilot.API\App_Data\jobpilot.db` matched the configured path and SQLite main file. No running API or dotnet writer was found. Exclusive file opens succeeded. With an empty WAL, the main file matched the preflight hash below.

SQLite online backup was reopened independently at `C:\Users\USER\JobPilotBackups\phase8-20261217-1318\jobpilot.db`. SHA-256 `4D4ECD68B9D8F69A3AE337AA336EBB580C110E652387D4062B7089B8E80B0D07`. Source and backup both matched the 13-entry history and all 34 table fingerprints below. Integrity ok and zero foreign-key violations.

Under an immediate write transaction the source was checked again. Applied only the reviewed EF SQLite script from entry 13 (20261216160835_AddCompanyIntelligence) to entry 14 (20261217034127_AddDailyDigest). Checked before commit, on reopen and after API shutdown. All 34 historical tables retained their counts and fingerprints, including 130 jobs, 219 listings, 89 companies and 130 associations. Integrity ok, zero foreign-key violations. DigestPreferences, DailyDigests, DailyDigestItems and DailyDigestRuns were empty. DDL matched all four primary keys, five foreign keys and five indexes, including unique owner/date publication, unique unfinished run per owner/date and unique rank per Digest.

Development API ran on loopback with the verified absolute SQLite connection override and paid providers and schedulers disabled for this process. Health returned ok, OpenAPI listed all five operations and CSRF issued a token. Anonymous GET settings, PUT settings with CSRF, GET today, GET history and GET detail all returned 401. Authenticated checks on this database NOT RUN because there are zero accounts. Server stopped. Post-migration SHA-256 before and after startup `855BE8ABC68AC88BB44A40DA1C2F514ABFE6DBBA150DB7E5B125B5DA7E39F10A`.

Reused the 1,130 passing tests above without rerunning suites. The second browser timeout and historical Company Intelligence instability remain open for Phase 9 Beta verification. Single-instance scheduling only. PostgreSQL runtime NOT RUN.

## Approved pre-migration plan (historical)

Target verified read-only at `D:\1)Job\JobPilot\backend\JobPilot.API\App_Data\jobpilot.db`. Before and after SHA-256 202AA1D4DF11668FD5CAA846AA0B8EA5671C5F7587A9568171A00950856261B6, empty WAL, unchanged SHM, integrity ok and zero FK errors. The 8B upgrade rehearsal on the identical checkpoint preserved 34 business tables, checked unique daily and rank constraints and restrictive references. Fresh schema also exercised in 8D.

Approve only 20261217034127_AddDailyDigest from history entry 13 below. Stop API and writers, recheck effective path, locks, history and fingerprints. Stop on drift. Use SQLite online backup including committed WAL into a new timestamped file outside the repository. Reopen independently and verify integrity, foreign keys, history, counts and fingerprints before applying. Record backup path and hash. Require entry 14 only, empty DigestPreferences, DailyDigests, DailyDigestItems and DailyDigestRuns with keys, indexes and FKs, all historical rows unchanged including 130 jobs, 219 listings, 89 companies and 130 associations. Repeat checks after startup with providers and schedules disabled, health, OpenAPI, CSRF and anonymous protected-route checks, then stop. No synthetic records. On failure stop writers, retain both files and obtain separate authorization before restoration from the verified backup. No automatic rollback.

Temporary host, synthetic database and test resources removed. No credentials, existing backups or global switches changed. No staging, commit or push.

## Pre-migration development checkpoint

Migration order

- 20261117033936_InitialIdentityAndInvitations
- 20261119095606_ConvertInvitationTimestampsToUtcTicks
- 20261125085217_AddSearchProfiles
- 20261208113807_AddGlobalJobDiscovery
- 20261212061549_AddGoogleJobsDiscoveryAndEnrichment
- 20261212073246_AddDirectSourceCrawling
- 20261214072934_AddListingLifecycleEvidence
- 20261214105828_AddSalaryEvidence
- 20261214124353_AddApplicationUrls
- 20261215012321_AddPersonalJobs
- 20261215062038_AddPersonalMatching
- 20261215182245_AddCommuteIntelligence
- 20261216160835_AddCompanyIntelligence

SHA-256 per table over sorted JSON rows in schema order (integers as decimal strings, rows joined with LF).

| Table | Rows | SHA-256 |
|---|---:|---|
| AspNetRoleClaims | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| AspNetRoles | 2 | 1FFBEB899251274C9CE9B7A1C43D5C2C8BCBEE5B0CAEB13F373355C620F980C7 |
| AspNetUserClaims | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| AspNetUserLogins | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| AspNetUserRoles | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| AspNetUserTokens | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| AspNetUsers | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| CommuteResults | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| CommuteRuns | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| Companies | 89 | 8E344108246C112FCA23B5E55D87E16A2055AFF477ECCB6A2960E3B63E8ECB38 |
| CompanyLocationResearch | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| CompanyResearchReports | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| CompanyResearchRuns | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| CompanyResearchSources | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| DiscoveryRuns | 14 | 48FB9EF1A9CB7C44FB601261AE552095AFAAAD4D43D71F83CBE352F67EF94FB5 |
| Invitations | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| JobApplicationStatusHistory | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| JobApplications | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| JobCompanies | 130 | 62CBB5DB2FB9F07D3979F1853E6687FDA314F6819FEEC5A4B5F0CCF641B66D16 |
| JobInterviews | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| JobMatchResults | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| JobSourceListings | 219 | 1ED762E8516C9EDB492F0695043E27646B228E04E3C6086FFEEDEFE9CC4D323A |
| JobSources | 8 | 50A8C96B7198CA210792BCCFAB92BA5940A044D1A14B4BA5B8897064932E68A6 |
| JobWorkplaceLocations | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| Jobs | 130 | A682F8C7C77106D40570AAE7BD0B14D52BDBDE4605C2388AA20F4C1F24FA3C9E |
| MatchingRuns | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| SearchEmploymentTypes | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| SearchKeywords | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| SearchLocations | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| SearchProfiles | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| SearchSkills | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| SearchWorkArrangements | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| UserCommuteSettings | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| UserJobs | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
