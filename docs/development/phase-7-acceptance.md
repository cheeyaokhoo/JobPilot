# Phase 7 integration and acceptance

17 December 2026 • master at 7b31b07 plus the existing Phase 7B/7C work and Phase 7D changes

**Phase 7 COMPLETE for offline SQLite development.** Offline implementation PASS, offline integration PASS, actual SQLite migration PASS. Source permission clearance BLOCKED, live DeepSeek verification NOT RUN, employee-review coverage NOT VERIFIED. Company research remains disabled. PostgreSQL runtime NOT RUN. Production deployment BLOCKED.

## Acceptance matrix

| Item | Verdict | Evidence |
|---|---|---|
| D01 isolation | PASS | Environment override, absolute-path check before startup, EF connection and SQLite main path checked, negative test and unchanged file hashes |
| D02 association | PASS | 130 jobs linked to 89 companies on a migrated copy, regression for distinct trading names, locations and conflicting attribution |
| D03 identity | PASS | Associated and Unresolved, original employer label retained, independent identity unavailable |
| D04 availability | PASS | Three documented reasons, neutral fallback, independent cache and execution state |
| D05 source clearance | BLOCKED | No exact usable page cleared end to end |
| D06 controlled integration | PASS | Test HTTP transport through production pipeline, validator, persistence and authenticated endpoints |
| D07 live DeepSeek | NOT RUN | No authorization, zero paid requests, zero billable units, US$0 |
| D08 running research UI | PASS | Headless Chrome with real React, Kestrel, SQLite, two authenticated accounts and synthetic transport |
| D09 other entry points | PASS | Recommendations and My Jobs returned to the same selection, filters and scroll |
| D10 migration | PASS | Rehearsal and actual SQLite upgrade verified under Authorization B |
| D11 unified verification | PASS | 1,063 passing on the final code, frontend rerun noted below |
| D12 security and cleanup | PASS | Isolation, authorization, safe report handling, cleanup and documentation |

## Isolation and identity before Authorization B

The [permanent rules](../../AGENTS.md) require independent intended-path and effective-configuration checks. JOBPILOT_EXPECTED_DISPOSABLE_DB opts into the guard with Database__Provider and ConnectionStrings__Default. It rejects relative paths, mismatches, App_Data under the API content root, missing files and symbolic links. Use newly created files only. It cannot establish that arbitrary hard links are safe. The EF data source is checked again before opening and PRAGMA database_list verifies main. A regression rejects the development target without opening it.

The real database was fingerprinted before and after. A byte-identical copy was possible because WAL was empty. All audit queries ran on copies. SHA-256 values stayed identical, including the shared memory file.

| File | SHA-256 |
|---|---|
| jobpilot.db | CE52A4080D6C75FE6261A92A1D37CE531C6385F2B421BECCB0E18A524F728F9B |
| WAL, zero bytes | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| SHM | FD4C9FDA9CD3F9AE7C962B0DDF37232294D55580E1AA165AA06129B8549389EB |

The first browser test host bound the wrong port. The proxy failed to connect and automatic review rejected authenticated writes against port 5000. That host was stopped. A fresh test host explicitly bound 127.0.0.1:53871. The test checked the connected file with spaces in its path and matched the listening PID to the verified test process before browser use. No browser writes were redirected to port 5000.

| Repeated exact employer labels | Jobs | Decision |
|---|---:|---|
| Marriott International | 12 | Separate, brand alone |
| Social Multiway Sdn Bhd, Peopleperks International Sdn Bhd | 11 each | Group within each exact legal-form label |
| Agensi Pekerjaan Asia Recruit Sdn Bhd | 8 | Same employer label only, no client inference |
| YSC Metal Sdn Bhd | 7 | Exact label |
| Alice F&B Sdn. Bhd. (Sushi Kazoku) | 6 | One full label and location, consistent Ricebowl and MauKerja listing evidence |
| Hepmil Malaysia Sdn Bhd | 4 | Exact regional legal-form label |
| KPJ Healthcare | 4 | Separate, group versus facility unclear |
| The Kreatix Media | 3 | Separate, no verified legal context |
| Sunway Medical Centre, Oracle Msc, Acestar | 2 each | Separate, insufficient entity context |

The old algorithm predicted 94 companies. Six Alice records in Ijok, Selangor now form one, reducing the total to 89. The new key retains the entire parenthetical label and place. It requires a recognizable Sdn Bhd or Sdn. Bhd. marker, no conflicting listing names or supplied locations, and no delimiter ambiguity. Track Con Trading (M) and Drawbridge Technologies (M) retain their regional markers. Randstad and Randstad Malaysia remain separate. No general case, internal whitespace, punctuation, alias or suffix collapse was justified. No independent legal verification is implied. The same rule is frozen into both pending, unapplied migrations and implemented for future discovery. The model schema is unchanged from 7B. Recreate earlier disposable Phase 7 databases to pick up the revised backfill.

[CompanyView](../api/phase-7-company-intelligence-contract.md) now separates employer label from association status. There is no verified legal name, industry, official website, country or identity-confidence evidence suitable for a header. No guesses or report schema changes. Configuration or credential failure returns ServiceDisabled. An unsuitable or provisional identity returns IdentityUnconfirmed. An eligible name without usable pages returns NoPermittedSources. Existing reports remain readable. Cooldown and capacity are independent.

## Research, security and browser evidence

A synthetic page registration and HTTP handler in the test assembly replaced outbound traffic. The runtime used the real Search, Fetch and JSON requests, evidence filtering, worker, validator and transactional publication. One successful investigation used one simulated query, one URL and one analysis. The approved excerpt was normalized, a restricted result excluded, and an attempted VerifiedFact downgraded to ReportedClaim. An invalid evidence ID produced InvalidResponse and preserved the previous report. A restricted-only result produced LimitedInformation without Fetch or analysis. The complete suite also covered malformed and oversized responses, timeout, zero retries, duplicate prevention, two-slot capacity, exact cache and cooldown boundaries, interrupted recovery and rollback.

The five runtime OpenAPI routes carry cookie security and mutation CSRF metadata. Tests cover unauthorized requests, missing CSRF, cross-company run mismatch, shared status without initiator ID, and initiator-only cancellation. The browser observed an explicit start, active reload, polling to publication, another user's read, duplicate reuse, fresh cache reuse, owner cancellation preserving the report, invalid refresh retaining the previous report, limited wording and the missing-permission explanation. No automatic start occurred on navigation, focus, reload or polling. Progress displays attempts. A first logout assertion counted a legitimate poll after login redirected to the active company. A separate check waited longer than the three-second polling interval while signed out and after navigation away. Both stopped polling. Admin saw observer controls on return and the owner cancelled the outstanding run.

Recommendations with mode=RuleOnly and My Jobs with view=saved both restored the exact URL including selection and scroll 120 → 120 pixels. Before and after recommendation and saved-job responses matched, including ranking, scores, personal state and commute indicators. No research POST occurred. [Phase 7C evidence](../api/phase-7c-company-intelligence-frontend.md) covers unchanged safe text and source rendering, keyboard use, responsive layout and Explorer return. No new visual accessibility certification is claimed.

## Authorization A • live verification blocked

Reviewed 17 December 2026. Candidate **Indah Water Konsortium Sdn Bhd** is in the audited catalogue. No page below is registered. Public search was used for permission review only.

| Exact candidate | Discovery and retrieval | Storage, analysis, attribution and restrictions |
|---|---|---|
| [Wikidata Q6015650](https://www.wikidata.org/wiki/Q6015650) | Public discovery. [Wikidata licensing](https://www.wikidata.org/wiki/Wikidata:Licensing) covers structured contributions under CC0. The search summary and arbitrary rendered HTML are not isolated structured fields. | CC0 structured facts can be reused with provenance retained. The reviewed label and aliases lack the exact Sdn Bhd identity needed by this pipeline. No approval for mixed page excerpts or provider summaries. |
| [Department of Environment report](https://storage.data.gov.my/environment/eqr_2023.pdf) | Publicly discoverable. The [official OpenAPI FAQ](https://developer.data.gov.my/faq) states CC BY 4.0 for platform data. Coverage of this particular hosted PDF, third-party material and generated search text was not established. | No automated retrieval, excerpt storage or AI authorization inferred. If covered, preserve author, source, license link and changes. The provider cannot guarantee isolation of a licensed passage. |
| [KPJ corporate terms](https://kpjhealth.com.my/terms-and-conditions) and review sites | Prior [probe](phase-7-deepseek-company-research-probe.md) identified restrictions. Public snippets confer no additional permission. | No retrieval, storage or AI use approved. No employee-review coverage. No LinkedIn, paywall bypass or third-party contact. |

**Do not dispatch or request payment approval yet.** First clear one exact identity-bound page for search results, retrieval, excerpt retention, summarization, attribution and navigation. Confirm public hosting, redirect safety, billing, current prices and a reliable input bound. The following single-run proposal is conditional on those prerequisites and separate owner approval.

- One disposable investigation for the candidate above. POST https://api.deepseek.com/v1/tools/search once, one query, eight results maximum. POST https://api.deepseek.com/v1/tools/fetch once, one approved URL. One billable unit maximum per tool under the probe assumptions.
- One deepseek-flash JSON POST to https://api.deepseek.com/chat/completions. At most 16,000 serialized bytes, proposed 17,000 input tokens including framing and 6,000 output tokens. The input estimate is not a guaranteed provider cap. Stop before dispatch if the bound cannot be confirmed.
- Probe peak estimate 2 × $0.00075 + 17,000 × $0.30/M + 6,000 × $1.20/M = **US$0.0138 before tax**. No guaranteed billing maximum. Zero retries. 45 seconds per call and 180 seconds overall.
- Stop on missing permission, identity mismatch, unsafe target, timeout, error, cap, truncation or invalid evidence. Require one assistant completion with stop, exact source and quote correlation, conservative claims, atomic publication and a cached repeat. Insufficient evidence can be limited. Unused stages remain unverified. No alternate company or native-tool repeat.

## Authorization B • completed 17 December 2026

The approved target was D:\1)Job\JobPilot\backend\JobPilot.API\App_Data\jobpilot.db. No writers were running. Exclusive access succeeded on the database and sidecars. The original hash matched the rehearsal and WAL was empty. SQLite online backup was reopened and verified against history, integrity, foreign keys and every historical table.

- Backup at D:\1)Job\JobPilot-backups\phase7-pre-migration\20261217-112212\jobpilot.db
- Backup SHA-256 14454E514BEDF5CB9E79CC879F800F5B07FFE050EE9D86C9ADADED222CDA98BF
- Adjacent before.json, after.json and startup.json contain counts and SHA-256 fingerprints. The original 29 business tables matched at every stage. All 34 business tables matched across API startup.
- EF listed only the approved migration pending. History advanced from 12 to 13. The list below corrects two omissions in the proposal, AddDirectSourceCrawling and AddApplicationUrls, both already applied.
- 130 original jobs and 219 listings preserved. All 130 jobs linked to 89 companies. Six Alice F&B Sdn. Bhd. (Sushi Kazoku) jobs share one company. Zero users, research runs, sources or reports. Integrity returned ok and foreign-key checks returned no violations before, after and following startup.
- Solution build passed with zero warnings and errors. Reused the unified tests below. Frontend parallel instability remains non-blocking.
- Local API started with paid features and discovery scheduling disabled for that process. Health, OpenAPI and CSRF reads returned 200. All five company paths appeared. Anonymous jobs and company GET requests returned 401 as expected. Authenticated reads on this database were not run because it has no users. The verification API was stopped. No live research or rollback occurred.

Pre-upgrade 12 migrations in order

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
20261215012321_AddPersonalJobs
20261215062038_AddPersonalMatching
20261215182245_AddCommuteIntelligence
```

Applied only **20261216160835_AddCompanyIntelligence**. Five new tables and no new historical columns. Companies contains Id, IdentityKey and Name. JobCompanies contains JobId and CompanyId. CompanyResearchReports contains CompanyId, RunId, PublishedAt, Limited and Content. CompanyResearchSources contains CompanyId, EvidenceId and Metadata. CompanyResearchRuns contains Id, CompanyId, Initiator, State, Failure, StartedAt, FinishedAt, Searches, Fetches, Analyses, InputTokens, OutputTokens and EstimatedUsd. Verified 89 companies, 130 links and no reports, sources or runs. No new users or synthetic entries.

Original 29 business tables have 130 Jobs, 219 JobSourceListings, 8 JobSources, 14 DiscoveryRuns and 2 AspNetRoles. All other business tables have zero rows, including identity users, claims, logins, roles membership, tokens, invitations, profiles and preferences, personal jobs, applications, history, interviews, matching and commute tables. EF lock is empty. SQLite sequence has one row.

The final disposable run moved history from 12 to 13. All 29 historical tables compared equal using SHA-256 over sorted row JSON with exact integer values. Aggregate fingerprint 1562b54ec3d91f0a55a3f608eadb8c6847e8e75ff6e3598af7a15b25ae7f2ada. Integrity returned ok before and after, zero foreign-key violations. On failure stop writers, preserve failed files and verified backup, report the difference and obtain explicit restore approval before replacing any files. Restore the consistent backup with stale sidecars isolated, reverify Phase 6 history and integrity, and use the compatible application revision.

## Unified verification and cleanup

Baseline 615 backend and 444 frontend passed. Final unchanged code round

| Check | Outcome |
|---|---|
| Solution build | PASS 0 errors, 0 warnings |
| Backend | PASS 618 passed, 0 failed, 0 skipped |
| Frontend | PASS 445 passed, 0 failed, 0 skipped, 21 files |
| TypeScript and Vite | PASS, main bundle 513.46 kB minified, chunk warning |
| NuGet including transitive and npm audit | PASS no reported vulnerabilities |
| SQLite and PostgreSQL snapshots | PASS no pending model changes |
| PostgreSQL SQL | PASS 20261216160839_AddCompanyIntelligence generated, including adjusted initialization |
| PostgreSQL runtime | NOT RUN, deployment gate |
| Git whitespace | PASS |
| Lint | NOT RUN, no configured script |

First parallel frontend run had 443 passes and two failures in invitation focus and route replay. Both passed in a complete rerun with three workers, without code, timeout or assertion changes. Parallel sensitivity remains unresolved. EF CLI 10.0.12 warned about runtime 10.0.16.

Temporary test hosts, launch overrides, synthetic accounts, databases, scripts and reports were removed. The test-only HTTP fixture remains for regression. No credentials, unrelated switches, real database, backups, probe artifacts or Git history were modified. No automatic research, live provider traffic or Phase 8 work. Deployment remains blocked pending PostgreSQL runtime, licensing, live integration, operational limits and environment checks.
