# Phase 2F Global Job Domain and Discovery

## Scope and current state

Phase 2F establishes the shared job data model, persistence, normalization rules, source adapter boundary, and internal discovery orchestration. It does not add frontend screens or HTTP endpoints. When Phase 2F shipped (2026-12-08) it also had no hosted worker, schedule or operational source integration, and the four initial sources were disabled placeholders. Later phases added a SerpApi channel, direct crawlers and a scheduler; the current state is in the source table below and in [Project status](../PROJECT_STATUS.md).

The data is global shared catalogue data. No job or source record stores a user's preferences, saved state, notes, match result, or other personal information. User-owned job workflows must be modeled separately and scoped to the authenticated principal on the backend.

## Persistence model

| Entity | Purpose | Important relationships and constraints |
|---|---|---|
| `Job` | Normalized shared job posting | Has common normalized identity and current aggregate status; no user owner |
| `JobSource` | A source definition and enablement flag | Stable unique `Code`; seeded with four disabled source codes |
| `JobSourceListing` | Original source-specific record and provenance | Required Job and Source foreign keys; unique `(JobSourceId, ExternalJobId)` and `(JobSourceId, CanonicalUrl)` when non-null |
| `DiscoveryRun` | One per-source execution and counters | Required Source foreign key; records timestamps, status, counts, and bounded error summary |

The listing is the provenance record: it retains the source's original title, company, location, description, URL, optional external ID and publication time, content hash, source status, and first/last-seen/update times. A normalized `Job` can be linked to multiple source listings. Deleting a source or job with listing/run history is restricted by foreign keys.

`JobSourceListing.SourceStatus` records one source's report. `Job.Status` is recomputed from all linked listings: any Active source makes the job Active; all Closed makes it Closed; all Expired or Unavailable makes it Expired; mixed/unknown states yield Unknown. A source that was not observed in a run is not automatically marked closed or expired.

SQLite stores these UTC `DateTimeOffset` values as integer UTC ticks, following the provider-specific convention already used for invitations. PostgreSQL retains native timestamp-with-time-zone mapping. The corresponding SQLite and PostgreSQL migrations and snapshots are maintained separately under `backend/JobPilot.Migrations.Sqlite` and `backend/JobPilot.Migrations.PostgreSql`.

## Normalization and update policy

`JobListingNormalizer` is deterministic and deliberately conservative:

- It collapses whitespace, makes all-uppercase title tokens readable, trims trailing source punctuation, and creates lowercase alphanumeric identity keys.
- It removes common Malaysian/English company legal suffixes from the company identity key, while preserving the display name.
- It maps `KL` and `Kuala Lumpur` to `Kuala Lumpur, Malaysia`; other locations remain source-provided after whitespace cleanup.
- It strips HTML markup and active script/style/noscript contents from descriptions, decodes entities, and collapses whitespace.
- [Phase 2G.1C salary rules](phase-2g-1c-salary.md) supersede field-by-field salary merging. All discovery paths replace the four salary fields together. Versioned listing evidence preserves independent detail and search observations across runs.
- It maps known employment and work-arrangement values; unknown values remain null.
- It canonicalizes only absolute HTTP(S) URLs without user-info, drops common tracking query parameters, and sorts the remaining query keys. The original URL is retained separately.

Within a source, a listing is identified first by `(source, external ID)`, then by `(source, canonical URL)`. Repeated source listings update that source's provenance and shared Job fields. Non-empty values from the same source may replace existing values; blank values do not erase stored values. When a new source listing is linked to an existing shared Job, it fills only missing common fields so a second source does not overwrite the established display data.

Cross-source matching requires an exact normalized title, company key, and non-null location match, and exactly one candidate already linked to another source. Ambiguous matches and postings without a location create a separate Job. This favors avoiding false merges over maximizing deduplication. Unique database indexes remain the final guard for source identity; a conflicting listing is skipped and counted.

Each source run is serializable and limited to 500 observed listings. A bad record increments the run error count and processing continues. A source-level exception is isolated so later sources can still run. Runs record Succeeded, PartialFailure, Failed, Skipped, or Cancelled. The global service uses an in-process gate to prevent overlapping discovery calls in one application process; this is not distributed coordination.

## Adapters and source permission status

Adapters implement `IJobSourceAdapter` in the Application layer; Infrastructure registers the current source adapters. An adapter must return raw listing fields and must report whether it is operational. Add a real adapter only after its collection method and access authorization are confirmed, then add adapter-specific normalization/ingestion tests and update this document.

### Current source status (updated 2026-12-14)

Every `JobSource` row is still seeded disabled (`IsEnabled = false`); an operator enables a source with `--discovery-source --code <code> --enable`. "Operational" means an adapter exists and can run.

| Source (`code`) | Current state | Collection route |
|---|---|---|
| JobStreet (`jobstreet`) | Not crawled directly (Cloudflare 403, restrictive terms) | Listings only through SerpApi Google Jobs application links; DeepSeek Fetch enrichment disabled |
| Indeed (`indeed`) | Not crawled directly (Cloudflare 403) | Listings only through SerpApi application links |
| Hiredly (`hiredly`) | Operational direct adapter (Phase 2G) | Polite crawler: list pages + JSON-LD detail |
| Ricebowl (`ricebowl`) | Operational direct adapter (Phase 2G) | Polite crawler: job sitemap + JSON-LD detail |
| MauKerja (`maukerja`) | Operational direct adapter (Phase 2G, shared class with Ricebowl) | Same as Ricebowl; jobs linked by the shared 10-character id |
| MYFutureJobs (`myfuturejobs`) | Not implemented (browser-rendered SPA) | None |
| Google Jobs (`google_jobs`) | Operational discovery channel | SerpApi; listings stored under the real source |
| Other (`other`) | Attribution bucket | Unrecognized application-link domains from SerpApi |

The source terms reviewed below are unchanged. The user accepted the robots.txt risk for the Phase 2G crawlers; enabling a source remains the operator's decision.

### Source review snapshot, 2026-12-08 (historical)

This is the review recorded when Phase 2F shipped. It is kept for reference; the table above is the current state.

As reviewed on 2026-12-08, all source records and adapters were disabled:

| Source | State on 2026-12-08 | Reason |
|---|---|---|
| JobStreet Malaysia | Disabled placeholder | Its [terms](https://my.jobstreet.com/terms) and [robots policy](https://my.jobstreet.com/robots.txt) restrict automated gathering/scraping without written permission; no approved feed or permission is configured. |
| Ricebowl Malaysia | Disabled placeholder | The [terms](https://www.ricebowl.my/terms-condition) require authorization for systematic collection; no permission or approved feed is configured. |
| MauKerja Malaysia | Disabled placeholder | Its [terms](https://www.maukerja.my/terms-condition) prohibit systematic automated extraction absent prior written consent; none is configured. |
| Hiredly Malaysia | Disabled placeholder | A public jobs page exists, but an authorized automated collection route and applicable permission have not been confirmed. |

These source reviews are a status snapshot, not permanent legal advice or authorization. Recheck the current source terms before enabling collection. No browser scraping is implemented.

### Operational probe attempt, 2026-12-09

A bounded, low-frequency probe of the clean entry points was attempted for JobStreet Malaysia (`https://my.jobstreet.com/jobs` and its keyword search forms) and Indeed Malaysia (`https://malaysia.indeed.com/jobs?q=…&l=…`). Both sources returned HTTP 403 from Cloudflare edge protection on every request, including a `.NET 10` `HttpClient` confirmation run: JobStreet served the “Just a moment...” managed-challenge page (its `robots.txt` is also 403), and Indeed served its “Security Check” / “Additional Verification Required” page. Three rounds per source used strictly sequential requests with 4–6 s delays; each run stopped at the first 403, and no bypass (proxy, stealth, CAPTCHA, cookie injection, browser automation) was attempted. No job HTML was served, so these direct adapters remain unimplemented. Raw samples, per-round request metadata, and the reports are in `probe-output/jobstreet/probe-report.md`, `probe-output/indeed/probe-report.md`, and `probe-output/probe-summary.md`.

### Phase 2G direct crawlers and scheduler, 2026-12-12

The user decided to crawl Hiredly, Ricebowl and MauKerja directly at low frequency and accepted the robots.txt risk; the terms reviewed above are unchanged and enabling a source remains the operator's decision. Hiredly, Ricebowl and MauKerja now have operational template-driven adapters (the Ricebowl and MauKerja placeholders are replaced by one shared adapter class); their JobSource rows stay seeded disabled and are enabled per source with `--discovery-source --code <code> --enable`. MYFutureJobs was probed and is not implemented (browser-rendered SPA); its `myfuturejobs` row is seeded disabled. JobStreet and Indeed are still not crawled directly. A hosted scheduler (off by default) now covers scheduling/time zone, request budgets and retry/back-off. See [Phase 2G direct sources and scheduler](phase-2g-direct-sources-and-scheduler.md).

### Google Jobs discovery channel and DeepSeek enrichment, 2026-12-12

Direct JobStreet/Indeed collection remains blocked. Discovery was instead implemented as a SerpApi Google Jobs channel (`google_jobs` source) whose application links are attributed to real source rows, and JobStreet detail enrichment was implemented through the DeepSeek Fetch API (disabled by default because only 2/10 sampled JobStreet pages were retrievable). This adds the seeded sources `indeed`, `other`, `google_jobs`, minimal provenance/enrichment columns on `JobSourceListing`, and the `AddGoogleJobsDiscoveryAndEnrichment` migration per provider. The existing `IJobSourceAdapter` boundary is unchanged; the channel uses a dedicated `IGoogleJobsSourceAdapter` because one run produces listings for multiple sources. See [SerpApi Google Jobs and DeepSeek enrichment](serpapi-google-jobs-and-deepseek-enrichment.md).

## Migration and verification

Use the existing provider-specific migration workflow and explicitly select `SQLite` or `PostgreSQL`; API startup does not apply migrations. The initial migration is `AddGlobalJobDiscovery`; the later channel/enrichment phase adds `AddGoogleJobsDiscoveryAndEnrichment` in each provider project (three new source rows and six nullable listing columns). Both provider model snapshots report no pending model changes. Tests verify that the SQLite migrations create the four tables, enforce source identity indexes, seed the source rows, and add the channel columns. PostgreSQL migration application and runtime behavior have not been verified against a PostgreSQL server.

## Deferred work

The following require later scope and are not implemented here (Phase 2G later added direct Hiredly/Ricebowl/MauKerja adapters, request budgets, retry/back-off and a single-instance scheduler): multi-instance coordination, user-facing discovery APIs, job browse UI, matching, personal job actions, expiration policy based on missed runs, and production PostgreSQL runtime verification. Add each endpoint to OpenAPI before frontend use; derive any personal owner identity from the authenticated server principal.
