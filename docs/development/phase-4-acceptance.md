# Phase 4 acceptance · 2026-12-15

Proceed directly to Phase 5 Personal Matching on SQLite. The approved development database upgrade is complete. Phase 5 implementation has not started.

| Decision | Verdict | Evidence or limit |
|---|---|---|
| Phase 4 Backend | PASS | 459 tests, SQLite |
| Phase 4 Frontend | PASS | 238 tests, type check and production build |
| Phase 4 Integration | PASS | Chrome, real API, all 14 operations |
| User Data Isolation | PASS | Two users and Admin, SQLite |
| Phase 4 Overall | PASS | Development scope |
| Actual Development Database Migration | PASS | Approved, backed up, upgraded and restarted |
| Phase 5 Development Readiness | PASS | Migrated SQLite available |
| Production Deployment Readiness | FAIL | PostgreSQL runtime and concurrent writes NOT RUN |

## Baseline and regression

Started on master at `4332f5d` with existing unstaged and untracked Phase 3/4 work and no staged changes. Preserved it. The reported 457 backend and 233 frontend tests increased to **697 combined**.

- PASS · `dotnet restore JobPilot.slnx -p:NuGetAuditMode=all`, solution build with --no-restore (0 warnings, 0 errors), `dotnet test backend/JobPilot.Tests --no-build` (459 passed, none failed or skipped). Direct and transitive vulnerability scan reported none across seven projects.
- PASS · Existing lockfile installation, TypeScript --noEmit, npm test (238 passed across 13 files), npm run build. Lint NOT RUN because no script is configured.
- PASS · Reviewed the ten original Phase 4B tests by assertion. They cover authorization, flags and pagination, progress and corrections, interview boundaries, historical paging, OpenAPI, changing global evidence, concurrent status edits, racing writes with rollback, and migration constraints. Added two tests for six listing states with bounded reads and simultaneous save/unsave. Extended migration fixtures with existing Identity and Search Profile data including skills.
- Added five frontend cases covering draft protection and delayed session responses. Strengthened notification and local time checks. No new packages, schema changes or regenerated migrations.

## API, ownership and business rules

PASS · Compared the [contract](../api/phase-4-personal-job-management-contract.md), runtime OpenAPI, endpoint handlers, TypeScript DTOs and Chrome requests. Under `/api/v1/my-jobs`, Chrome exercised all of the following.

| Suffix | Methods |
|---|---|
| Collection, /summary, /{job} | GET each |
| /{job}/saved, /{job}/ignored | PUT and DELETE each |
| /{job}/notes, /{job}/application | PUT each |
| /{job}/application/status, /{job}/application/history | PATCH status, GET history |
| /{job}/interviews | GET and POST |
| /{job}/interviews/{round} | PUT |

List rows exclude private notes. Detail, optional application, nullable timestamps, history and rounds match the client. Status and type use string values. **OpenAPI metadata limitation** · nullable request strings in the generated status and round schemas are more permissive than validation. Supply status and, for rounds, scheduledAt and interviewType as required by the client and contract. Responses use UTC. Input times require an offset or Z. Query length is bounded at 200, page starts at 1, page size defaults to 20 and accepts 1–100. Location allows 2,000 UTF-16 units and notes 10,000.

- Cookie and CSRF tests cover missing sessions (401), invalid input or token (400), inaccessible identifiers (404) and ignoring a tracked application (409 APPLICATION_EXISTS). Principal ownership applies through the job, application and interview chain including for Admin. Forged ownership fields cannot select another user. Reads do not create relationships. Personal responses use private, no-store caching. Shared Explorer results omit private notes and round details.
- Save and Ignore clear the opposite flag. Restore does not save. Unsaving preserves notes, application and interviews. A corrected NotApplied record still has hasApplication and blocks Ignore. Explicit Mark as Applied is idempotent. The external Apply link has no recording action, verified in frontend tests without visiting a destination.
- Same-status updates add no history. Correction retains rounds and history. Reactivation uses PATCH status. Round edits leave progress independent. SQLite races cover save/unsave, save/ignore, ignore/apply, duplicate apply and concurrent status updates. History stays contiguous. Forced history insertion failure rolls back the transaction.
- Explorer excludes ignored rows for the current owner before counting and paging. includeIgnored=true exposes them without mutation. Saving and applying keep jobs visible. Tests cover last-page recovery, status conflicts, stale responses, URL filters, sorting and Phase 3 search, salary and lifecycle behavior. My Jobs page sizes 1 and 6 incurred equal read counts within five queries. Explorer retains its query budget. Production volume remains untested.
- Controlled SQLite fixtures cover Active, Candidate, Unknown, Stale, Expired and Closed. Saved rows, status, notes, rounds and history survive independently of availability. Ineligible links stay unavailable. Global deletion is restricted. No lifecycle fixtures were written to the development database.

## Browser and frontend evidence

PASS · Chrome used the Vite frontend and actual HTTPS API with discovery scheduling disabled. An exclusive copy with empty WAL passed integrity and foreign-key checks and was upgraded before workflows. Two disposable users and one Admin were used. No external job or meeting destination was opened.

- Save, unsave, ignore, show ignored, restore and explicit apply synchronized list and detail. Fixed feedback uses a click-through status or alert outside normal flow, cleared on navigation or timeout (4.5 s success, 15 s error). Saved state shares the action row. First two card tops stayed at 365 and 608.625 CSS px across Save. After Ignore the replacement first card started at 365 px.
- Notes-only, saved and ignored records gave three All rows, one Saved and one Ignored. Opened Applications and Interviews empty states. Managed an Unknown job and paged sorted Saved results to page 2 at size 1. **PARTIAL** for additional populated filter combinations in Chrome. Automatic approval review reached its usage limit before that extra run. Automated tests cover filter and sort behavior.
- Created, edited and cleared notes, preserving newlines and literal markup. Backend tests accepted 10,000 characters and rejected 10,001. Drafts remain in memory. Chrome confirmed cancellation on Home, Explorer, My Jobs, Search Profile, another job, Back, Forward and refresh. Explicit discard navigated away and saving cleared the guard. Logout and login as the second user showed an empty list and clean direct detail. Expiring cookies during a dirty save redirected to login without a blocker. Admin also saw zero rows.
- Session changes invalidate old token waits, CSRF retries and unauthorized callbacks. Delayed error regressions, view cleanup and account-switch tests complement the browser checks. No claim of a live cross-account network race.
- Applied → Screening → Interviewing → NotApplied → Applied retained five history entries and two rounds, then progressed to Offered. One round completed and the other was cancelled. Kuala Lumpur 2027-01-12 10:00 stored as 02:00Z and 14:30 as 06:30Z. New York displayed the latter as 01:30. Invalid normalized local times are rejected. Past dates and upcoming boundaries are covered by tests.
- Independent SQL counted distinct owner relationships, non-NotApplied applications, Interviewing and Offered applications, future or current Scheduled rounds and ignored relationships. All six API and rendered counts matched in this order.

| State | Saved | Submitted | Interviewing | Offered | Upcoming | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| Two scheduled rounds | 1 | 1 | 1 | 0 | 2 | 0 |
| Corrected | 1 | 0 | 0 | 0 | 0 | 0 |
| Offered | 1 | 1 | 0 | 1 | 0 | 0 |

No document overflow at 1440, 1024 or 390 px. Mobile tabs wrap to expose Ignored. Tab stayed inside the interview dialog and Escape restored focus to Add interview. Accessible labels and status feedback are also covered by component assertions. Mobile Explorer Back restored scrollY 1950. Physical devices and screen readers NOT RUN.

[Save feedback](personal-saved.png) · [Desktop](personal-desktop.png) · [Laptop](personal-laptop.png) · [Mobile record](personal-mobile.png) · [Dialog](personal-dialog.png) · [Mobile list](personal-list.png)

## Migration and operational safety

PASS · Fresh and upgraded SQLite tests exercised the four business tables, uniqueness, mutually exclusive flags, restrictive Job deletion, account-dependent cascades and preservation of existing global, Identity and profile data. Both provider model checks reported no pending model changes. PostgreSQL SQL generated from 20261214124358_AddApplicationUrls through 20261215012326_AddPersonalJobs creates four tables with unique indexes, checks and foreign keys, without dropping or altering existing tables. No authorized disposable PostgreSQL server was available.

After owner approval, stopped test servers and checked for writers. Opened `D:\1)Job\JobPilot\backend\JobPilot.API\App_Data\jobpilot.db` exclusively with zero-length WAL. Created a new backup at `App_Data/backups/phase4-20261215-pre.db` under the API directory. Source and backup SHA-256 matched `C4AF97713C38B440F36E4076C0ADC60BD5696A7E276BA78AF6CBF201C04AE5F4`. Integrity, foreign keys and row comparisons passed before migration.

The 20 existing tables held 130 Jobs, 219 JobSourceListings, 8 JobSources, 14 DiscoveryRuns and 9 migration records. All other tables were empty. Original history in order:

```text
20261117033936_InitialIdentityAndInvitations
20261119095606_ConvertInvitationTimestampsToUtcTicks
20261125085217_AddSearchProfiles
20261208113807_AddGlobalJobDiscovery
20261212061549_AddGoogleJobsDiscoveryAndEnrichment
20261212073246_AddDirectSourceCrawling
20261214072934_AddListingLifecycleEvidence
20261214105828_AddSalaryEvidence
20261214124353_AddApplicationUrls
```

Executed from repository root with SQLite selected and scheduler disabled:

```powershell
$env:ConnectionStrings__Default="Data Source=$PWD\backend\JobPilot.API\App_Data\jobpilot.db"
dotnet ef database update 20261215012321_AddPersonalJobs --project backend/JobPilot.Migrations.Sqlite --startup-project backend/JobPilot.API --context JobPilotDbContext --no-build -- --provider Sqlite
```

Only the targeted migration ran. History increased to 10. All original rows compared equal against the backup. UserJobs, JobApplications, JobApplicationStatusHistory and JobInterviews were empty. The updated API started locally and initialized only the standard Admin and User roles. After stopping it, integrity_check returned ok, foreign_key_check returned no violations, all original business data matched and there were zero users or personal rows.

Rollback procedure if needed: stop writers, preserve the failed main file and matching WAL/SHM together, verify the backup hash and integrity, restore the backup to the original path without stale sidecars, use the previous compatible application, then recheck history, counts and foreign keys before reopening. Account for any newer writes before restoring.

Removed disposable accounts, database copy, browser profiles, public certificate export and servers. Retained the approved backup. No discovery, third-party application services, scheduler, staging, commits, branch changes or pushes. Whitespace checks cover tracked diffs and new source files.

Before production, verify PostgreSQL migrations, ownership, writes, rollback and contention on an authorized instance. Also address production-scale queries, long-running scheduling, physical devices, screen readers, Node 24.8.0 below the test dependencies’ 24.15.0 requirement and EF tools 10.0.12 behind runtime 10.0.16.
