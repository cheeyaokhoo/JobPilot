# SerpApi Google Jobs discovery and DeepSeek Fetch enrichment

## Scope and current state

This phase replaces direct JobStreet/Indeed scraping — which their Cloudflare edge policies blocked
(see [`probe-output/`](../../probe-output/probe-summary.md)) — with:

- **Google Jobs via SerpApi** as the discovery channel (`engine=google_jobs`). SerpApi is only a
  discovery channel: every result carries application links that are attributed to the real
  `JobSource` (`jobstreet`, `indeed`, `hiredly`, `ricebowl`, `maukerja`, or the generic `other`).
- **DeepSeek Fetch** (`POST https://api.deepseek.com/v1/tools/fetch`) for JobStreet detail
  enrichment. The adapter calls api.deepseek.com with an `IHttpClientFactory` `HttpClient`; DeepSeek
  performs the outbound page request. Enrichment is **disabled by default** because only 2 of 10
  sampled JobStreet pages were retrievable through DeepSeek Fetch (20%, below the 70% threshold).
- **Offline, versioned extraction templates** derived from the user's saved pages
  (`probe-samples/`), executed by a generic `TemplateDrivenExtractor`. No browser automation and no
  direct HTTP request to JobStreet/Indeed is part of the product.

The Google Jobs discovery service and enrichment service are invocable from the API project as
manual operational commands (section "Manual operations"). This phase added no hosted scheduler
or public HTTP endpoint; Phase 2G later added a scheduler (off by default) that can run the Google
Jobs channel.

## Data model changes

`JobSourceListing` gains six nullable columns (one `AddGoogleJobsDiscoveryAndEnrichment` migration in
each provider migration assembly):

| Column | Purpose |
|---|---|
| `DiscoveryChannel` | Records the discovery channel (`serpapi_google_jobs`) so the same listing can be identified as channel-discovered even though its `JobSource` is JobStreet/Indeed/etc. |
| `DiscoveryChannelJobId` | Bounded Google identity for deterministic re-run matching (see BUG-005 below). |
| `SourcePostedText` | Raw relative posting text (`"3 days ago"`) while the converted UTC value lives in `SourcePublishedAt`. |
| `OriginalSalaryText` | Raw salary string (`"RM 180K–RM 300K a year"`) while normalized values live on `Job`. |
| `DetailEnrichedAt` | Last enrichment attempt, used for the "not tried in the last X days" rule and failure back-off. |
| `DetailContentHash` | SHA-256 of the fetched Markdown, used to detect changed detail content. |

New `JobSource` seed rows: `indeed`, `other`, `google_jobs`. The channel run uses the
`google_jobs` source for its `DiscoveryRun`; listings are stored under their real source row. An
index on `(DiscoveryChannel, DiscoveryChannelJobId)` supports re-run matching. There is no parallel
job/listing table; normalization, deduplication, status recalculation, and `DiscoveryRun` reporting
reuse the Phase 2F pipeline.

SQLite keeps UTC `DateTimeOffset` values as integer ticks. PostgreSQL uses native `timestamp with time zone`.

### BUG-005 — Google identity storage

The adapter retains the provider response. Persistence trims surrounding whitespace and treats blank IDs as absent.
Ordinary IDs up to 200 UTF-16 code units retain their value. Longer IDs, IDs containing NUL and IDs matching
the reserved pattern `^sha256:v1:[0-9a-f]{64}$` are stored as `sha256:v1:` followed by the lowercase hexadecimal
SHA-256 digest of the complete trimmed UTF-8 value. Hashing an incoming digest-shaped string prevents it from
matching the unrelated job whose stored digest it resembles. The digest cannot recover the original value.

Lookup uses this key within the discovery channel, then existing source IDs and canonical URLs.
SQLite also checks the old oversized raw key, even when the application route changes. Revisiting a legacy listing
converts its oversized key in the candidate transaction. Other listings remain untouched. A historical short ID
that already has the exact reserved shape is ambiguous without a schema discriminator. Such a raw input relies on
source-link evidence for legacy matching and never uses its literal value as an alternative digest lookup.
The existing index and 200-character column require no migration.

### BUG-006 — Persistence diagnostics

Google candidate failures retain the run ID, source, exception types and available PostgreSQL SQLSTATE and
schema identifiers. Only database-reported names use the `pg.` prefix. `EF length` describes an observed
string length in Unicode scalar values versus the configured maximum on an affected entry. It does not
establish which column triggered the database exception. Summaries omit failed values, exception text,
SQL and parameters. Existing limits are 500 characters per fragment and 1,900 per combined summary.
The [Google persistence tests](../../backend/JobPilot.Tests/GoogleJobsPersistenceTests.cs) exercise mocked
SerpApi results on both providers through the [PostgreSQL test selection](../../scripts/Test-PostgreSql.ps1).

## Discovery flow and source attribution

`SerpApiGoogleJobsAdapter` reads `SerpApi:ApiKey`, builds `GET {BaseUrl}/search?engine=google_jobs&q=…&location=…&gl=my&hl=en[&next_page_token=…]`,
and yields one `RawGoogleJob` per `jobs_results[]` entry. Pagination uses
`serpapi_pagination.next_page_token`; the retired `start` parameter is never used. Each result is
mapped as follows:

- title = `job_title`/`title`, company = `company_name`, location = `location`,
  description = `description` with `job_highlights` merged in, salary =
  `detected_extensions.salary`, employment type = `detected_extensions.schedule_type`, remote =
  `detected_extensions.work_from_home == true`, posted raw text = `detected_extensions.posted_at`
  (converted with `RelativePostedAtParser`, raw kept), via/source_link/share_link/job_id kept.
- Each retained option carries its observed navigation URL separately from the identity URL.
  Distinct routes for the same identity merge into the listing's nullable ApplicationUrlsJson
  across runs. GoogleOption and GoogleSource distinguish explicit options from source_link.
  Missing options do not clear earlier evidence. Apply AddApplicationUrls after AddSalaryEvidence.
  The default limit is ten retained routes per listing. Selection remains offline.
  See [application link governance](phase-2g-1d-application-links.md) for eligibility and storage limits.
  For identity, `apply_options[].link` is normalized (tracking parameters removed, Indeed redirect links
  rewritten to `/viewjob?jk=…`), attributed to a source by domain, and given an external id where
  the platform format is known (JobStreet `/job/{id}`, Indeed `jk`, best-effort for the others).
  Unrecognized domains become `other`. When no apply option exists, `source_link` is used as a
  fallback.
- `JobDiscoveryRepository.RunChannelAsync` persists one `Job` per SerpApi result and one
  `JobSourceListing` per distinct source identity. If any link already maps to an existing listing,
  or a listing with the same `DiscoveryChannelJobId` exists, the same `Job` is reused
  (deterministic grouping, no fuzzy cross-source matching needed for the group).
- Job updates are non-destructive: identities (title/company/location) refresh, a description is
  only replaced by a longer one, and missing salary/employment/category values may be filled.
  Empty values never remove stored values.
- [Phase 2G.2A quota protection](phase-2g-2a-serpapi-quota.md) validates the provider account before any search. The default 80% ceiling is rounded down. The default four-attempt cap includes pagination, retries and failures. Missing or inconsistent quota stops searches. HTTP 429 ends the run immediately.

### Secret handling

`SerpApi:ApiKey` and `DeepSeek:ApiKey` are bound through the Options pattern. In development they
come from the API project's User Secrets (`UserSecretsId` in `JobPilot.API.csproj`); in production
from environment variables (`SerpApi__ApiKey`, `DeepSeek__ApiKey`). Keys are never written to
appsettings, code, tests, logs, `DiscoveryRun` rows, or probe output. The SerpApi key travels in the
query string (required by the API), so no request URL is included in an exception or log message;
`SecretRedaction` strips `api_key=` values (and the configured key/bearer values) from every message
that can reach storage. The SerpApi client disables request logging and automatic redirects. Provider errors use fixed local diagnostics without raw response text.

## DeepSeek Fetch enrichment (JobStreet)

`JobStreetEnrichmentService` selects JobStreet listings whose description is missing or shorter than
`MinimumDescriptionLength` (default 300) and whose last attempt is older than `RecheckDays`
(default 7). For each candidate, it calls `POST https://api.deepseek.com/v1/tools/fetch` with
`{"url": …}` from an `IHttpClientFactory` client, sequentially, with a randomized 3–6 second gap and
a per-run cap (default 30). Responses are classified:

- 200 with Markdown → success; fields are extracted with the versioned
  `jobstreet.deepseek.v1.json` template + a small Markdown-to-text cleanup, the Markdown hash is
  stored in `DetailContentHash`, and `Job`/`JobSourceListing` values are updated non-destructively.
- 403 (DeepSeek security policy), 404 (unavailable/blocked/no extractable content), challenge-page
  text, 429, 402/401/5xx, malformed JSON → failure with a sanitized reason.
- Three consecutive failures stop the run; every attempt is recorded in `DetailEnrichedAt` so the
  same blocked page is not hammered again within the recheck window. The run itself is a
  `DiscoveryRun` row for JobStreet with counters and a bounded `ErrorSummary`. If the success rate
  is below `MinimumSuccessRatePercent` (default 70%) the summary explicitly says to keep the
  feature disabled.

Real test on 2026-12-12: 10 real JobStreet URLs from the saved JobStreet list page were attempted
through the DeepSeek Fetch API. **2 succeeded (20%)** and 8 returned 404; a production-shaped
enrichment run then attempted 10 candidates, got 1 success and 3 failures and stopped after 3
consecutive failures (PartialFailure, 25%). Therefore `Discovery:DeepSeekEnrichment:Enabled` is
`false` by default. DeepSeek bills $0.75 per 1,000 successful Fetch requests; the successful real
fetches performed in this work (1 API control + 2 saved samples + 2 smoke + 1 enrichment = 6)
correspond to about **$0.0045**; 404/403/timeouts are not billed.

## Offline extraction templates

Versioned JSON templates live in `backend/JobPilot.Infrastructure/Discovery/Templates/`:

| File | Content |
|---|---|
| `jobstreet.list.v1.json` | JobStreet search page: embedded state `window.SEEK_REDUX_DATA` (jsAssignment), cards at `$.results.results.jobs`, JSON fields + CSS `data-automation` fallbacks, URL `https://my.jobstreet.com/job/{externalId}`. Detail rules exist but are unverified (no saved detail page). |
| `indeed.list.v1.json` | Indeed search page: SSR cards `div.job_seen_beacon`, CSS fields, external id from `a[data-jk]`, URL `https://malaysia.indeed.com/viewjob?jk={externalId}`. Detail rules unverified. |
| `myfuturejobs.list.v1.json` | Optional experiment for the third saved page; not seeded/operational. |
| `jobstreet.deepseek.v1.json` | Markdown template used by the enrichment extractor. Validated against 2 real JobStreet Markdown pages; description capture stops before the `Employer questions`/`Company profile`/`Company information`/`Report this job advert` boilerplate. |

`TemplateDrivenExtractor` supports `json` (relative/absolute JSON paths over embedded states),
`jsonld` (JobPosting search), `css`/`attr` (small hand-written HTML DOM + selector subset),
`regex`, and `constant` strategies, plus per-card URL templates and required-field health reporting.
It reports `LastListingHealth`/`LastDetailHealth`; health is false when required fields are missing
or no cards were extracted. The extractor is used by the DeepSeek Markdown enrichment path and is
ready for the future browser extension. It is covered by fixture tests (sanitized excerpts committed
under `backend/JobPilot.Tests/Fixtures/`); full user-saved pages are read only when present locally
and are deliberately not committed because they contain account/session/personal data.

## Aggregator filter and scheduling (Phase 2G)

Application links whose host is on `Discovery:GoogleJobs:ExcludedApplicationDomains` (defaults: jobleads.com, trabajo.org, bebee.com, jooble.org, talent.com, jobrapido.com, glassdoor.*, linkedin.com) are dropped before persistence and counted in `DiscoveryRun.ExcludedLinkCount`; a result with no remaining link creates no Job. Existing listings are not deleted (`--aggregator-report` counts them). The channel can run from the Phase 2G scheduler (off by default) or `--discovery-run-all --sources google_jobs`; the per-run search cap and the 80% monthly quota stop still apply. See [Phase 2G direct sources and scheduler](phase-2g-direct-sources-and-scheduler.md).

## Manual operations

Run from the repository root (the API project environment loads User Secrets in Development):

```powershell
# SerpApi account quota only (not billed)
dotnet run --project backend/JobPilot.API -- --serpapi-account

# One-keyword smoke test: one SerpApi search, mapping/source/field stats, no database writes
dotnet run --project backend/JobPilot.API -- --google-jobs-smoke

# Persisted Google Jobs discovery run (quota-checks first; uses configured keywords)
dotnet run --project backend/JobPilot.API -- --google-jobs-run

# DeepSeek Fetch smoke over a URL list (no database writes; prints per-URL status)
dotnet run --project backend/JobPilot.API -- --deepseek-fetch-smoke --url-file tools/probe/urls/deepseek-jobstreet.txt --limit 10

# Import listings extracted from a user-saved JobStreet page through the normal persistence path
dotnet run --project backend/JobPilot.API -- --import-jobstreet-sample --html "probe-samples/jobstreet/<saved>.html"

# Production-shaped DeepSeek enrichment (disabled by default; --force is for manual testing)
dotnet run --project backend/JobPilot.API -- --enrich-jobstreet --force --limit 10
```

Migrations are not applied at API startup; apply them explicitly. Set `ConnectionStrings__Default`
to the target database first (for SQLite, `Data Source=` plus the absolute path of
`App_Data\jobpilot.db`); without it the design-time factory writes to a temporary `design.db`.
For example

```powershell
dotnet ef database update --project backend/JobPilot.Migrations.Sqlite --startup-project backend/JobPilot.API --context JobPilotDbContext -- --provider Sqlite
```

## Verification and limitations

- SQLite migration, persistence/idempotency, quota stop, 429 handling, URL/source mapping,
  posted-at conversion, secret redaction, enrichment classification/stop rules, non-destructive
  merge, template extraction/health and schema tests are covered by xUnit against SQLite and
  recorded fixtures/mocks. No automated test calls SerpApi or DeepSeek.
- PostgreSQL migration application/runtime is not verified here (SQL generation only).
- Scheduling: when this phase shipped there was no scheduled worker. Since Phase 2G the Google
  Jobs channel can also run from the scheduler (off by default, and the `google_jobs` source must
  be enabled); enrichment is still manual only. The service and standalone adapter use the same SearchBudget policy.
- The sampled Google Jobs page contained no JobStreet apply links, so JobStreet attribution was
  validated by unit tests/fixtures rather than by a live SerpApi result. Indeed was present (4 links).
- The saved Indeed page contains the user's email/CSRF/session data; raw saved pages are not
  committed and are excluded by `.gitignore`. Only sanitized excerpts are test fixtures.
- DeepSeek Fetch retrieves only a minority of live JobStreet pages (2/10) and Google Jobs exposes no
  JobStreet link in the first result page for `software engineer`; enrichment is therefore disabled
  by default and the detail templates remain unverified against real detail HTML.
