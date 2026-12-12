# Phase 2G — Direct-source crawlers and scheduled discovery

## Scope and decisions

Phase 2G adds polite direct crawlers for **Hiredly**, **Ricebowl** and **MauKerja**, an experimental probe of **MYFutureJobs** (blocked: not implemented), an aggregator-link filter for the SerpApi Google Jobs channel, and a `BackgroundService` scheduler that runs discovery at 12:00 and 18:00 Asia/Kuala_Lumpur. The scheduler is **off by default**.

Fixed decisions for this phase:

- The user accepted the risk of not strictly following robots.txt; crawling is low-frequency and polite instead (rules below). Source terms reviewed in Phase 2F ([phase-2f-global-job-discovery.md](phase-2f-global-job-discovery.md)) still apply; enabling a source is the operator's decision.
- JobStreet and Indeed are not crawled directly (SerpApi only). LinkedIn is out of scope. DeepSeek Fetch enrichment stays off.
- No browser automation, proxy rotation, fingerprint spoofing, captcha solving or cookie injection. No Redis, Hangfire, Quartz or other scheduler framework; no new package dependency.

Probe evidence and per-source conclusions: `probe-output/{hiredly,ricebowl,maukerja,myfuturejobs}/probe-report.md` and [probe-output/probe-summary.md](../../probe-output/probe-summary.md).

| Source | Status | Discovery | External id |
|---|---|---|---|
| Hiredly (`hiredly`) | Implemented | List pages `/jobs?page=1..N` (`__NEXT_DATA__`, newest first); sitemap `lastmod` is uninformative | Job UUID from the detail page |
| Ricebowl (`ricebowl`) | Implemented | Job sitemap `rb_job.xml` → newest child, `lastmod` window (2 days) | 10-character id in `/job/{id}-{slug}` |
| MauKerja (`maukerja`) | Implemented (same adapter class as Ricebowl) | `mk_job.xml` → newest child, `lastmod` window | Same 10-character id; shared with Ricebowl |
| MYFutureJobs (`myfuturejobs`) | **Not implemented** — Angular SPA, data only via browser-side calls to an undocumented credentialed backend | — | — |

All JobSource rows stay seeded **disabled**. An operator enables a source with `--discovery-source --code <code> --enable`.

## Components

Application (`JobPilot.Application/Discovery/DirectSources`, `…/Scheduling`):

- `CrawlPoliteness`, `CrawlSession` — per-source limits and the per-run request budget (every attempt, retries included, consumes one unit).
- `IDirectJobSourceAdapter : IJobSourceAdapter` — two phases: `DiscoverCandidatesAsync` (sitemap or list pages) and `FetchDetailAsync` (one detail page → `RawJobListing` + template health counts).
- `SitemapParser` (DTD prohibited, no external resolver), `BlockDetection`, `ExtractedJobMapper`.
- `DirectSourceDiscoveryService` — one run of one source: discover → incremental skip → fetch details within budget → template health check → persist through the Phase 2F pipeline.
- `DiscoveryScheduleCalculator`, `DiscoverySchedulerLoop`, `ScheduledDiscoveryRunner`, `IDiscoveryRunGuard`, `ISchedulerClock`.

Infrastructure (`JobPilot.Infrastructure/Discovery/DirectSources`, `…/Scheduling`):

- `PoliteHttpFetcher` (named `HttpClient` `direct-crawl` via `IHttpClientFactory`, `UseCookies = false`, ≤5 redirects).
- `TemplateDirectSourceAdapter` base with `HiredlyAdapter` and `RicebowlMauKerjaAdapter` (one class; the JobSource code and configuration select the site).
- `JobDiscoveryRepository.DirectSources.cs` — run rows, incremental touch, persistence, DB run guard.
- `DiscoveryRunAllService`, `DiscoverySchedulerService : BackgroundService`.

Templates (`JobPilot.Infrastructure/Discovery/Templates`, all `verified: true` against saved probe pages): `hiredly.list.v1.json`, `hiredly.detail.v1.json`, `ricebowl-maukerja.detail.v1.json`.

## Politeness rules (enforced in code)

| Rule | Default | Where |
|---|---|---|
| One request at a time per host (process-wide) | — | `PoliteHttpFetcher` per-host gate |
| Random gap between requests to the same host | 3–6 s (configurable per source) | `MinimumDelaySeconds` / `MaximumDelaySeconds` |
| Requests per source per run | 150 | `MaxRequestsPerRun`; `--max-requests` can only lower it |
| Request timeout | 30 s (60 s for the 10 MB Ricebowl/MauKerja sitemaps) | `TimeoutSeconds` |
| Transient retries (timeout, network error, 408, 5xx) | ≤2, exponential back-off 2 s, 4 s | `MaxTransientRetries` |
| 401/403/429, Cloudflare/captcha challenge page, login redirect | Stop the source's run immediately, run `Failed` | `BlockDetection` → `SourceBlockedException` |
| Cancellation | `CancellationToken` through every call; run recorded `Cancelled` | service + fetcher |
| User agent | `JobPilot/0.1 (personal job discovery; low-frequency)` (configurable) | `Discovery:DirectSources:UserAgent` |

Probes used stricter caps (≤20 requests per round; MYFutureJobs 6–10 s gaps and ≤10 requests per round).

## Incremental crawling and template health

- A candidate whose listing (matched by `(JobSourceId, ExternalJobId)` or canonical URL) had its **own detail page fetched by a direct run** within `RecentlySeenDays` (default 3) is not fetched again; only `LastSeenAt` of the listing and its Job is updated. The fetch time is stored in the existing `JobSourceListing.DetailEnrichedAt` column (no new column). A listing known only from a SerpApi link is fetched once so the full direct data replaces the short snippet.
- Template health = required-field hits / required fields over all detail pages of the run. Below `MinimumTemplateHealthPercent` (80) the run is `Failed` with "Template may be broken…" and **nothing is written**. After `MinimumPagesForHealthCheck` (3) pages below the threshold the run stops early to save requests. A list page with 0 cards or <80 % required fields also fails the run.

## Identity and cross-source deduplication

Direct listings go through the Phase 2F `PersistListingAsync` (serializable transaction, normalization, status recalculation):

1. Same source: `(JobSourceId, ExternalJobId)`; then, for Ricebowl/MauKerja, a legacy `{id}-{slug}` external id written by Phase 2F/SerpApi is matched and **upgraded** to the bare id; then canonical URL. A SerpApi listing for the same page is therefore updated, not duplicated, and keeps its Job.
2. New listing: a Job of a listing with the same id in a **shared-identity source** (Ricebowl ↔ MauKerja, same job database in English and Malay) is reused; otherwise the existing conservative exact title/company/location cross-source match.
3. SerpApi links to `https://www.maukerja.my/en/job/{id}-…` resolve to the same 10-character id.

## Aggregator filter (SerpApi channel)

`Discovery:GoogleJobs:ExcludedApplicationDomains` (empty = defaults `jobleads.com`, `trabajo.org`, `bebee.com`, `jooble.org`, `talent.com`, `jobrapido.com`, `glassdoor.*`, `linkedin.com`). An entry matches the host and its subdomains; `name.*` matches any suffix (glassdoor.com, .com.br, .ca). Excluded links create no `JobSourceListing`; their count is stored in `DiscoveryRun.ExcludedLinkCount`. A result with no remaining link is skipped (no Job). Company and ATS links are not listed and stay under `other`. Existing data is **not deleted**; `--aggregator-report` only counts it.

## Scheduler

- `Discovery:Scheduler`: `Enabled` (default **false**), `TimeZone` `Asia/Kuala_Lumpur` (IANA, Windows id fallback), `Times` `["12:00","18:00"]`, `MissedRunToleranceMinutes` 10, `StaleRunMinutes` 180, `Sources` (ordered, each with `Enabled`; default order `google_jobs, hiredly, ricebowl, maukerja, myfuturejobs` with `myfuturejobs` disabled).
- The loop computes the next local slot strictly after now and waits for it. If it wakes more than the tolerance after the slot (machine asleep, previous run overran), the slot is skipped and logged — **missed runs are never caught up**.
- Sources run sequentially; each is isolated (an exception becomes a `Failed` outcome and the next source runs).
- Overlap protection uses database state only (no distributed lock): a source with a fresh `Running` `DiscoveryRun` is skipped; a `Running` row older than `StaleRunMinutes` is marked `Failed` with a note. An in-process gate also prevents two runs of one source in one process.
- A source runs only if the scheduler entry is enabled **and** `JobSource.IsEnabled` is true **and** an operational adapter exists. Google Jobs additionally needs `Discovery:GoogleJobs:Enabled`; its per-run search cap and 80 % monthly-quota stop are enforced inside `GoogleJobsDiscoveryService` and are not bypassed.

## Schema change

Migration `AddDirectSourceCrawling` (SQLite `20261212073246`, PostgreSQL `20261212073255`), additive only: nullable `DiscoveryRuns.RequestCount`, `IncrementalSkipCount`, `ExcludedLinkCount`, and the seeded disabled `myfuturejobs` JobSource. SQLite application verified; **PostgreSQL application/runtime not verified**.

## Manual commands (run from `backend/JobPilot.API`)

```
dotnet run -- --discovery-source --code hiredly --enable        # or --disable; prints the state
dotnet run -- --discovery-run-all                               # all scheduler-enabled sources, in order
dotnet run -- --discovery-run-all --sources hiredly,ricebowl --max-requests 20
dotnet run -- --aggregator-report                               # counts existing aggregator listings; deletes nothing
```

`--discovery-run-all` exits with code 2 if any source failed. Ctrl+C cancels the current run (recorded `Cancelled`).

## Limitations

- MYFutureJobs is not collected (browser-rendered SPA). Recommendation: official feed/API, or rely on SerpApi links.
- Hiredly's sitemap `lastmod` is uninformative, so only the newest `ListPages` (default 3 × 30) list pages are considered per run.
- Ricebowl/MauKerja read only the newest child sitemap (~10 MB) per run.
- Part-time hourly pay published as `MONTH` by Ricebowl/MauKerja is stored as published.
- Single-instance design: no distributed lock; stale-run detection is time-based.
