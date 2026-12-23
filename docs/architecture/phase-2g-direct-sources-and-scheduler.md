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
| Ricebowl (`ricebowl`) | Implemented | Job sitemap `rb_job.xml` → up to two recent children, `lastmod` window (2 days) | 10-character id in `/job/{id}-{slug}` |
| MauKerja (`maukerja`) | Implemented (same adapter class as Ricebowl) | `mk_job.xml` → up to two recent children, `lastmod` window | Same 10-character id; shared with Ricebowl |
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
- Startup checks the latest slot within tolerance and claims it only once in DiscoveryScheduleSlots. The loop then waits for future slots and skips late wakes outside tolerance. See [timing and recovery](phase-2g-2b-scheduler-reliability.md#timing-and-recovery).
- Sources run sequentially; each is isolated (an exception becomes a `Failed` outcome and the next source runs).
- [Phase 2G.2B](phase-2g-2b-scheduler-reliability.md) rejects simultaneous same-source operations across scopes. A Running row at or below the age limit blocks execution. Older unowned rows remain unchanged and cease to block. An active local lease remains effective regardless of age.
- A source runs only if the scheduler entry is enabled **and** `JobSource.IsEnabled` is true **and** an operational adapter exists. Google Jobs additionally needs `Discovery:GoogleJobs:Enabled`; the [shared quota policy](phase-2g-2a-serpapi-quota.md) caps attempts including retries and pagination. Manual Google runs and smoke bypass scheduler switches but still require sufficient quota. The database guard cannot reserve provider allowance across processes.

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
- Ricebowl/MauKerja each read up to two matching children under the existing request budget. See the Phase 2G.1B rules below.
- Part-time hourly pay published as `MONTH` by Ricebowl/MauKerja is stored as published.
- Single-instance design: no distributed lock; stale-run detection is time-based.

## Phase 2G.1B — bounded sitemap coverage

Ricebowl and MauKerja each use MaxChildSitemaps = 2 in API configuration. A lower limit of one remains supported. Accept HTTPS on the configured host and default port, with no credentials, query or fragment on child URLs. Match the configured pattern and numbered root path (rb_jobN.xml or mk_jobN.xml). Ignore duplicate paths. If all eligible children have non-future dates, take newest first with numeric tie breaking. Missing or future dates fall back to ascending numeric suffix, as in the recorded indexes. The sister HTTP client stops on redirects so they cannot change hosts or bypass request accounting.

Combine eligible detail entries under the existing 12-hour informativeness check and two-day UTC date window. Keep the latest metadata per ordinal canonical URL before applying the shared 2,000 candidate maximum. Each request and retry uses the same per-source session, including the index and children. With a 150-request budget and no retries, two child reads leave 147 possible detail requests. A recoverable child failure records the path in DiscoveryRun.ErrorSummary. One usable child gives partial coverage. No usable children gives failure. Blocks stop the source and exhausted budgets stop requests. Absence never closes a listing.

### Independent source details

The 10-character alphanumeric ID is case-sensitive. Preserve legacy slug matching and link verified sister IDs before considering normalized attributes. A conflicting sister ID prevents fallback by title, company and location. Reject detail identity mismatches. A recent local detail can skip a request only with matching canonical URL and ID, no newer lastmod than the local fetch, local description and effective Active status. Lastmod is a refresh hint. There is no persisted history of sitemap timestamps.

Cross-site detail reuse remains deferred under the safety gate. DiscoveryRunAllService coordinates sources but each adapter supplies its own complete RawJobListing. The Watsons fixtures share an ID and company, while title, description, category and application path are localized. The sitemap provides URL and optional lastmod. Persistence requires OriginalTitle and OriginalCompanyName, and the direct write path marks detail retrieval. A new sibling cannot be written from an observation alone without manufacturing fields. Existing fresh siblings already skip via their own evidence. Stale, missing or conflicting siblings require independent details. No cross-run cache, copied evidence or synthetic source listing is used.

Offline DirectSourceRunTests cover selection, canonical overlap, the combined cap, isolated failures, host stops, budget exhaustion, incremental refresh, legacy IDs and case-sensitive conflicts. These checks do not establish live inventory coverage.
