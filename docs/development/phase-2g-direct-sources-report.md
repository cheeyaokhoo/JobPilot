# Phase 2G — direct sources and scheduler: implementation report (2026-12-12)

Only commands and runs actually executed in this session are recorded. Design: [Phase 2G direct sources and scheduler](../architecture/phase-2g-direct-sources-and-scheduler.md).

## Probe

| Source | Requests | Result |
|---|---|---|
| Hiredly | 11 (3 rounds) | crawlable |
| Ricebowl | 10 (2 rounds) | crawlable |
| MauKerja | 10 (2 rounds) | crawlable |
| MYFutureJobs | 6 (2 rounds, 6–10 s gaps) | blocked for plain HTTP (SPA); not implemented |

All responses HTTP 200; no 403/429, challenge, captcha or login page. Reports: `probe-output/{source}/probe-report.md`.

## Real low-frequency runs (dev SQLite database)

Preparation: dev DB copied to a scratch backup, migration `AddDirectSourceCrawling` applied with
`dotnet ef database update` (SQLite), then `--discovery-source --code {hiredly,ricebowl,maukerja} --enable`.
Google Jobs was **not** run (no SerpApi searches spent).

Command (from `backend/JobPilot.API`): `dotnet run --no-launch-profile -- --discovery-run-all --sources hiredly,ricebowl,maukerja --max-requests 20`

### Run 1

| Source | Status | Candidates | Detail pages | Created | Duplicates (attached to an existing Job) | Requests | Template health |
|---|---|---|---|---|---|---|---|
| hiredly | Succeeded | 90 (3 list pages) | 17 | 17 | 0 | 20 | 100 % |
| ricebowl | Succeeded | 2,000 (lastmod window, capped by `MaxCandidates`) | 18 | 18 | 0 | 20 | 100 % |
| maukerja | Succeeded | 2,000 | 18 | 0 | 18 | 20 | 100 % |

Each run ended with "Request budget of 20 reached; remaining candidates wait for the next run." Exit code 0.

Field completeness after run 1 (listings of these sources; includes the one pre-existing SerpApi listing each for Ricebowl/MauKerja):

| Source | Listings | Jobs | External id | Location | Description > 200 chars | Salary text | Posted date | Employment type | Salary min | Category | Experience level |
|---|---|---|---|---|---|---|---|---|---|---|---|
| hiredly | 17 | 17 | 17 | 17 | 17 | 17 | 17 | 17 | 11 | 17 | 16 |
| ricebowl | 19 | 19 | 19 | 19 | 19 | 19 | 19 | 19 | 19 | 18 | 0 (not published) |
| maukerja | 19 | 19 | 19 | 19 | 19 | 19 | 19 | 19 | 19 | 18 | 0 (not published) |

Deduplication: the 38 Ricebowl + MauKerja listings belong to **19 Jobs** (every Job has one listing per site, linked by the shared 10-character id). No `(JobSourceId, ExternalJobId)` appears twice. The two pre-existing legacy `{id}-{slug}` listings were not in the newest crawled pages, so they were not upgraded in this run (upgrade is covered by tests).

### Run 2 (same command, immediately after)

| Source | Status | Incremental skips (LastSeenAt only) | Detail pages | Created | Duplicates | Requests | Template health |
|---|---|---|---|---|---|---|---|
| hiredly | Succeeded | 17 | 17 | 17 | 0 | 20 | 100 % |
| ricebowl | Succeeded | 18 | 18 | 18 | 0 | 20 | 100 % |
| maukerja | Succeeded | 18 | 18 | 0 | 18 | 20 | 100 % |

None of the run-1 detail pages was fetched again; the budget went to the next-newest jobs. After run 2: hiredly 34 listings / 34 Jobs; ricebowl 37 and maukerja 37 listings on **37 Jobs** (74 listings); total Jobs in the dev DB 110; still no duplicate `(JobSourceId, ExternalJobId)`. Exit code 0.

## Aggregator report (`--aggregator-report`, read-only)

Existing listings on excluded domains: **26 of 108** (not deleted): jobleads 6, trabajo 4, bebee 3, my.linkedin 3, jobrapido 2, jooble 2, talent 2, glassdoor .com/.com.br/.ca 1 each, www.linkedin 1. Jobs whose every listing is on an excluded domain: **3**. New SerpApi runs drop such links and count them in `DiscoveryRun.ExcludedLinkCount`; no SerpApi run was made in this phase.

## Build, tests, migrations

- `dotnet build JobPilot.slnx`: succeeded, 0 errors; warnings are the pre-existing NuGet advisories NU1902/NU1903 for `Microsoft.AspNetCore.Identity.EntityFrameworkCore` / `Microsoft.Extensions.Identity.Core` 10.0.15, no compiler warnings in a `--no-incremental` build.
- `dotnet test backend/JobPilot.Tests`: **194 passed, 0 failed** (128 before this phase + 66 new). One existing assertion changed: seeded source count 7 → 8 in `GoogleJobsPersistenceTests` (the new disabled `myfuturejobs` row), as already done in `GlobalDiscoveryTests`.
- `dotnet ef migrations has-pending-model-changes`: none for SQLite and PostgreSQL.
- SQLite migration applied to the dev DB. **PostgreSQL migration application/runtime: not verified.**

New tests (fixtures only, no network): `DirectSourceTemplateTests` (templates, sitemap/lastmod, config separation, MYFutureJobs shell), `DirectSourceRunTests` (SQLite: create + incremental skip, re-fetch after window without duplicates, 403/429/challenge stop, blocked sitemap, login redirect, health fail writes nothing, Ricebowl↔MauKerja one Job, Hiredly budget, disabled source, SerpApi legacy-id upgrade, SerpApi `/en/` link joins direct listing), `PoliteHttpFetcherTests` (block statuses, challenge, login redirect, ≤2 retries with back-off, 404 no retry, random gap, one in-flight request per host, budget, cancellation), `AggregatorFilterTests` (domain matching, no listing/no Job for excluded links, no deletion), `DiscoverySchedulerTests` (KL time zone, next occurrence, slot order, no catch-up, disabled loop, default off, running skip, isolation, cancellation, DB stale/fresh guard on SQLite, MYFutureJobs disabled never runs, Google Jobs off → skipped).

## Secret check

`grep` over `backend/`, `tools/`, `docs/`, `probe-output/`, `README.md` and both run logs for `sk-…`, `api_key=…` and 64-hex strings: no match. No key is in code, configuration, logs or probe output.
