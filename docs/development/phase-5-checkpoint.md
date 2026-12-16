# Phase 5D approval checkpoint • 15 December 2026

**Open.** No Phase 5D live inference or development migration yet. Phase 5B's single-job result is historical. PostgreSQL runtime remains unverified and production deployment remains blocked.

## Scope and evidence

Started on master at 4332f5d with an empty index relative to HEAD and substantial existing unstaged and untracked work. This included README, changelog, project status, API startup/configuration, Explorer, persistence, both provider snapshots, frontend routing, navigation, modal and API services, Phase 3–5 documentation and screenshots, matching and personal modules, endpoints, migrations, tests and UI. Preserve all of it. No staging or commits.

The [matching contract](../api/phase-5-personal-matching-contract.md) agreed with the six authenticated routes under /api/v1. POST /matching/runs and /matching/runs/{id}/cancel and GET /matching/runs/latest and /matching/runs/{id} return RunInfo. GET /recommendations and /recommendations/{jobId} return RecommendationPage and Recommendation with Dimension breakdown. Sorting stays on the server.

The disposable host used the API source with a temporary named matching HTTP handler, synthetic key, no User Secrets binding and no public test endpoint. Vite proxied localhost:5173 to https://localhost:7241 using the public dev certificate and normal TLS validation. Three temporary Identity accounts and 30 synthetic listings were added after migration. No scheduler, discovery, live model or external apply navigation. For pagination and deterministic holds only, the host used target 30, shortlist 10, concurrency 1, timeout 180s, no retry and cooldown 30 minutes for rules, zero for fake requests.

- **RuleOnly PASS.** Chrome through the authenticated API showed no run, then the enabled-profile requirement. A same-origin authenticated profile PUT returned 201. Generate scored 51 candidates, published 30, zero AI attempts. First result 85.3147, coverage 55%, rank 66.1189, displayed 85. Checked cooldown feedback, page two (#21), mode filter, direct detail and reload, unknown experience, save/unsave, ignore, apply and My Jobs (one ignored and one application). Changing skills withheld results with the stale message and did not start work. [Laptop](matching-rule.png)
- **Offline Hybrid PASS.** Real worker, semantic-3 client, validator, scoring, persistence, retrieval and Chrome. Two fake batches of five returned eight valid items and two unsupported numeric experience scores. PartialFailure / InvalidItems retained both billable attempts. Eight Hybrid rows at 87.0895, 55%, rank 67.4944 matched the API and rounded display. RuleOnly rows remained visible. Detail rendered literal ampersand text, C# matched, PostgreSQL related, Docker and Azure DevOps unevidenced, experience unknown. Apply link used HTTPS and noopener noreferrer. [Desktop](matching-desktop.png)
- **Cancellation and recovery PASS.** Leaving and returning preserved progress. With A held inside the provider, B queued. Cooperative cancellation left B queued until the worker became available, then Cancelled with no start or debit. A retained a one-request two-job reservation after cancellation, with eight cached hits. Completed and repeated terminal cancellation returned 409. Terminal poll count stayed 1 over another 3.6 s. Restart during a held call yielded Interrupted / Restart and retained the debit. Prior recommendations compared equal after restart and cancellation. SavedChanges test cancels between batches, preserving the first debit and previous publication. Older-run and changed-profile tests guard publication. [Progress](matching-running.png)
- **Isolation PASS for tested cases.** Anonymous 401, missing CSRF 400, private no-store responses. B and Admin each received 404 for A's run, detail and cancellation. Sign-out cleared the view. Chrome held A's detail response until B signed in and released it without displaying A's job. Admin route denied a regular user. Only normalized roles, skills, years, job title, excerpt, required years and random references enter the semantic DTO. Synthetic contact and embedded ignore instructions were filtered. Existing tests exercise identifiers, addresses, secrets, injection and markup. Heuristic filtering cannot guarantee removal of all sensitive text.
- **Responsive PASS on sampled Chrome views. Accessibility PARTIAL.** No horizontal overflow at 1440, 1024 or 390. Mobile Back restored scroll to 600 px and Forward reopened detail. Checked Tab navigation, status regions, cooldown, empty and blocked-network error with working retry. Invitation modal had an accessible label and focus inside, Escape restored the focused trigger. No screen reader, physical device or formal layout-shift measurement. [Mobile list](matching-list.png) · [Mobile detail](matching-mobile.png)
- **Budgets and cache.** Defaults 40 analyses per user, 400 global, 80 requests per Kuala Lumpur day, 40 shortlisted, 20 returned, batches of five, two workers, capacity ten, one retry, 30-minute cooldown, seven days cache. MatchingBudget commits attempts before dispatch. Integration tests cover concurrent reservations, local midnight, partial allowance, retry, failure, cooldown, cache reuse after numeric preference change, semantic version/input invalidation, restart and stale publication. No change to production settings.

## Quality and proposed live check

One synthetic profile throughout. Include Junior Software Engineer and Backend Developer. Skills C#, ASP.NET Core, SQL Server and REST API development. No exclusions, location, work or employment preferences, salary bounds or experience. MYR Monthly defaults. The first five rows are the **only** proposed live jobs. Exact descriptions follow the table. Scores below are observed deterministic results from MatchingAcceptanceTests. A dash means unknown.

| Job | Role | Skill | Match | Evidence % | Ranking | Semantic expectation |
|---|---:|---:|---:|---:|---:|---|
| Junior .NET Backend Developer |100|71.43|84.42|55|65.42|Core alignment, preferred gaps|
| Senior .NET Backend Developer |100|83.33|90.91|55|70.45|Technical fit, seniority unverified|
| Java Backend Developer |100|50|72.73|55|56.36|API overlap, no Java proficiency|
| React Frontend Developer |0|33.33|18.18|55|14.09|Limited API overlap, different role|
| Sales Executive |0|—|0|25|0|Unrelated, no invented skill evidence|
| Production Operator |0|—|0|25|0|Unrelated|
| Associate |0|—|0|25|0|Insufficient detail|
| Backend Developer, preferred tools |100|66.67|81.82|55|63.41|Required C# and SQL Server, half-credit weighting for preferred gaps|
| Backend Developer, PostgreSQL/MySQL |100|75|86.36|55|66.93|Related databases do not establish proficiency|
| Junior Software Engineer, repeated requirements |100|100|100|55|77.50|Count normalized equivalents once|

Seniority can outrank junior alignment when candidate years are missing. The rule matcher gives full role credit for the shared phrase. Related database evidence can also score highly. Review these qualitatively without changing approved weights. Existing policy tests cover hourly, annual, monthly, unreliable and missing pay, inactive or unsuitable jobs, saved, ignored, applied and corrected records. Unknown evidence carries no weight. The default 50% threshold withholds 25% rows unless new valid evidence qualifies them.

1. Develop and maintain RESTful APIs using C# and ASP.NET Core. Work with relational databases, including SQL Server. Familiarity with Docker and Azure DevOps is preferred. Applicants should be comfortable working with backend application services.
2. C# and ASP.NET Core required. Requires 7 years of experience.
3. Java and Spring Boot required. Develop REST APIs.
4. React and TypeScript required. Consume REST APIs.
5. Meet sales targets and manage customer accounts.

**Approval A requested.** One POST to https://api.deepseek.com/chat/completions, deepseek-flash, semantic-3 revision 3, five jobs in one batch, 4,096 input and 2,048 output maximum, no redirects or retries. The client accepts these overrides. An offline serialized five-item request measured 3,250 conservative input tokens including 384 framing allowance using the [Phase 5B ASCII byte bound](phase-5b-backend.md). Reverse-order fake results correlated 5/5. This verifies structure only. The extractor omits unrecognized prose including the sales excerpt. A real response may truncate.

Use a fresh isolated synthetic-only SQLite host, User Secrets in memory, no logging of credentials, one worker, daily 5/5/1, shortlist five and a single-use transport gate. Recheck exact prepared fields, references, ASCII content byte sum plus framing, model, endpoint, output cap and committed reservation before sending. Stop if uncertain. Generate once from Chrome, inspect validation, usage, billing and persisted scores against list/detail, capture the same results without regeneration. Expect five unique valid items, plausible independent dimensions, null experience throughout, no invented skills, no fixed numerical targets. Check 40/60 blend where supported and current eligibility. Report fallback or truncation without another call.

## Approval B requested independently

Target D:\1)Job\JobPilot\backend\JobPilot.API\App_Data\jobpilot.db. Disposable rehearsal checked for API writers, held exclusive read handles on main and WAL together and verified identical hashes on the copies before opening them. SHA-256 originals before and after testing:

- Main 62532BFA81BFC66A070DF940F02D577215B2B779C839FAA13A67C1F70CB67578
- WAL 14BC2AA0684EF4DE3AB2C647DB618AF7BF8C4088D94FEF68A429B890F5DDF041
- SHM C51E0039A874F7BD9D38824ED4EE28C4BA061274EC7C3A0792C3635D269C1A19

Current history, in order:

```
20261117033936_InitialIdentityAndInvitations
20261119095606_ConvertInvitationTimestampsToUtcTicks
20261125085217_AddSearchProfiles
20261208113807_AddGlobalJobDiscovery
20261212061549_AddGoogleJobsDiscoveryAndEnrichment
20261212073246_AddDirectSourceCrawling
20261214072934_AddListingLifecycleEvidence
20261214105828_AddSalaryEvidence
20261214124353_AddApplicationUrls
20261215012321_AddPersonalJobs
```

24 non-internal tables. Jobs 130, JobSourceListings 219, JobSources 8, DiscoveryRuns 14, AspNetRoles 2 and __EFMigrationsHistory 10. Zero each for AspNetUsers, AspNetUserLogins, AspNetUserClaims, AspNetRoleClaims, AspNetUserRoles, AspNetUserTokens, Invitations, SearchProfiles, SearchLocations, SearchKeywords, SearchEmploymentTypes, SearchSkills, SearchWorkArrangements, UserJobs, JobApplications, JobApplicationStatusHistory, JobInterviews and __EFMigrationsLock.

1. Stop JobPilot API and database writers, close SQLite tools, confirm no remaining handles or pending background work. Compare hashes, history and counts again. Investigate drift before writing.
2. Create a new timestamped directory under D:\1)Job\JobPilot-backups\phase5-pre-migration\. Copy main and WAL together under exclusive read locks as rehearsed. Verify SHA-256 and preserve those files untouched. Open a working copy with its WAL, check integrity, foreign keys, history and per-table data digests. Never restore SHM.
3. With approval only, use explicit SQLite connection, provider-specific EF project, API startup project and JobPilotDbContext to apply only 20261215062038_AddPersonalMatching. Expect history 11, 26 tables, empty MatchingRuns and JobMatchResults, unique indexes, range and foreign key constraints. Compare all old rows and prior history and repeat integrity and foreign_key_check. Rehearsal passed both checks before and after, all 22 non-EF tables retained identical data hashes and API startup succeeded on the migrated copy.
4. Start actual API briefly with AI and scheduling off, verify startup and anonymous rejection, stop and check for unintended changes. No fixtures. On failure stop writers, preserve the failed set and report. Verify recovery on a separate backup copy, then obtain explicit restore approval before replacing anything.

PostgreSQL migration 20261215062042_AddPersonalMatching generated from 20261215012326_AddPersonalJobs. SQL reviewed for two new tables, timestamp with time zone, filtered unfinished-run uniqueness, per-user/job uniqueness, foreign keys and range checks. EF uses status concurrency and repeatable-read snapshots on PostgreSQL. SQLite uses UTC ticks and serializable snapshots. Both model checks clean. EF CLI 10.0.12 warns about runtime 10.0.16. PostgreSQL runtime NOT RUN. Require isolated fresh and upgrade tests, concurrent admission, reservation, cancellation, restart and timestamp checks before deployment.

## Corrections and regression ledger

- Backend JobPilot.Tests started from the accepted 528-case suite. Baseline build and verification sequence succeeded. The full baseline test summary was truncated in the retained console output. Final 541 passed, zero failed or skipped, consistent with 13 additions and no removals. MatchingAcceptanceTests adds ten matrix rows and a bounded serialized batch check. MatchingIntegrationTests adds expiry and cancellation tests. Targeted runs passed 10 then 12 cases. Restore and solution build clean, zero compiler warnings or errors. Transitive audit reported no vulnerabilities across seven projects.
- Frontend Vitest baseline 291/291. Two focused red tests observed the first DOM mutation. AdminDashboardPage.test.tsx expected reload blocked but received allowed. SearchProfilePage.test.tsx expected allowed but received blocked. Both passed after moving only the beforeunload listeners to layout effects in GenerateInvitationDialog and SearchProfilePage. The earlier four fixes remain. RecommendationCard and RecommendationPanel pass context to shared PersonalActions, preserving saved-job feedback and Explorer wording. RecommendationsPage.test.tsx verifies the new message.
- App.tsx lazy-loads Admin and Search Profile behind existing guards with status and failure UI. Initial JS 522.52 → 486.73 kB (gzip 152.62 → 143.98). Separate 15.14 and 23.07 kB routes plus 0.33 kB shared helper. TypeScript and production build passed without the previous size warning. Lint NOT RUN, no script.
- Five consecutive normal full suites each passed 293 (5.48, 5.18, 5.89, 6.04, 5.54 seconds). Two simultaneous suites each passed 293 (7.60 and 6.51 seconds). A later verification session lost its terminal output during interruption. A complete recorded run passed 293 in 17.30 seconds. No known full-suite failures. Browser harness initially targeted the wrong unsave label, then used the actual Saved control.
- Final recorded total **834**. Temporary host, Chrome profile, public certificate copy, users, database, fixtures and provider override removed. Checked-in AI and discovery scheduler disabled. No live calls or secrets changes. No Phase 6 work. Final acceptance report, status and release documentation await approved checks.
