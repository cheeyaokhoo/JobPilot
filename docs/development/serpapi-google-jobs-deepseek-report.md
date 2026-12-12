# SerpApi Google Jobs + DeepSeek Fetch — implementation report (2026-12-12)

This report records only commands and runs actually executed in this session. The design is
documented in [SerpApi Google Jobs discovery and DeepSeek Fetch enrichment](../architecture/serpapi-google-jobs-and-deepseek-enrichment.md).

## 1. SerpApi verification request and actual response differences

One verification request was sent before writing the adapter
(`tools/probe/Invoke-SerpApiProbe.ps1`, 2026-12-12T06:08:52Z, `q=software engineer`,
`location=Kuala Lumpur, Malaysia`, `gl=my`, `hl=en`), and the sanitized response is
`probe-output/serpapi/round-01/google_jobs-software-engineer.sanitized.json` (80,614 bytes; verified
to contain no API key). Account API reported `Free Plan`, 250 searches/month, 249 remaining,
1 used that month (the request cost 1 search).

Actual response vs. the brief:

- Fields documented in the brief were present: `title`, `company_name`, `location`, `via`,
  `job_id`, `share_link`, `description`, `extensions`, `detected_extensions`, `job_highlights`,
  `apply_options[] {title, link}`.
- Additional fields present: **`source_link`**, **`job_title`**, **`thumbnail`**. The adapter uses
  `job_title ?? title` and `source_link` as the fallback link when `apply_options` is empty.
- `job_highlights` was present on all 10 results but **empty**; the adapter merges highlights into
  the description when they exist.
- `detected_extensions` only includes present keys; across the sample the observed keys were
  `posted_at`, `schedule_type`, `salary` (no `work_from_home` in this page). `work_from_home=true`
  is mapped to `Remote`; absence stays null.
- Pagination: 10 results per page, `serpapi_pagination.next_page_token` present, next URL form
  `…&next_page_token=…`. `start` is not used. The adapter follows the token only when
  `PagesPerKeyword > 1` (default 1 page/keyword).
- Apply-link domains in the sample: jobleads (6), trabajo (4), indeed (3), linkedin (3), bebee (3),
  jooble (2), talent.com (2), jobrapido (2), glassdoor (3), plus single ATS/company/other sites.
  **No JobStreet link appeared** on this page.

## 2. Source attribution design and schema changes

- SerpApi is a discovery channel, not a source. Each `apply_options[].link` is normalized (tracking
  removed; Indeed `/rc/clk`/`/viewjob` rewritten to `/viewjob?jk=…`), mapped to a `JobSource` by
  domain (`jobstreet.com`, `indeed.com`, `hiredly.com`, `ricebowl.my`, `maukerja.my`), with unknown
  domains stored under `other`. External ids are extracted where formats are known
  (JobStreet `/job/{id}`, Indeed `jk`); otherwise null and the canonical URL is the identity.
- One SerpApi result → one `Job`; distinct application links → one `JobSourceListing` each under
  their real source. Grouping is deterministic: an existing link listing or the same
  `DiscoveryChannelJobId` reuses the same `Job`; no fuzzy match is required inside a group.
  Repeated runs create nothing new (verified).
- Minimal schema change (one migration per provider,
  `AddGoogleJobsDiscoveryAndEnrichment`):
  - `JobSourceListing.DiscoveryChannel` (60), `DiscoveryChannelJobId` (200) — SerpApi provenance.
  - `JobSourceListing.SourcePostedText` (100), `OriginalSalaryText` (500) — raw values required by
    the brief while normalized values stay on `Job`.
  - `JobSourceListing.DetailEnrichedAt`, `DetailContentHash` (64) — enrichment recheck/hash state.
  - index `(DiscoveryChannel, DiscoveryChannelJobId)`.
  - new seeded sources `indeed` (f17073f6-…-005), `other` (…-006), `google_jobs` (…-007). The old
    four source rows are unchanged.
- Migrations generated: SQLite `20261212061549_AddGoogleJobsDiscoveryAndEnrichment`, PostgreSQL
  `20261212061558_AddGoogleJobsDiscoveryAndEnrichment`. `dotnet ef migrations has-pending-model-changes`
  reports **no changes** for both providers. SQLite migration was applied to the development database
  and is exercised by tests; PostgreSQL SQL was generated (25,286-byte idempotent script,
  `probe-output/app-smoke/postgres-migrations.sql`) but **not applied to a PostgreSQL server**
  (none available) — PostgreSQL runtime remains unverified.

## 3. Google Jobs smoke and persisted run results

Smoke command (one SerpApi search, no DB writes):
`dotnet run --project backend/JobPilot.API -- --google-jobs-smoke`, output
`probe-output/app-smoke/serpapi-smoke.txt`:

- jobs **10**, application links **43**, searches used **1**.
- source distribution of links: **other 37, indeed 4, maukerja 1, ricebowl 1** (no jobstreet/hiredly
  in this page).
- field completeness: title 100%, company 100%, location 100%, description 100%, employmentType
  100%, postedAt 80%, **salary 40%**, applyLinks 100%.
- Account API before/after: plan Free Plan, 250/month, 249 remaining, this-month usage 1 (the account
  endpoint did not visibly decrease after this second search; observed values are reported as-is).

Persisted run (`--google-jobs-run`, output `probe-output/app-smoke/serpapi-run.txt`):

- Run 1: status Succeeded, discovered 10, **created 10**, updated 0, duplicates 0, skipped 0,
  errors 0, searchesUsed 1. Database became 10 Jobs / 43 Listings.
- Run 2 (same keyword): status Succeeded, discovered 10, created 0, **updated 10**,
  **duplicates 43**, listings still 43, jobs still 10 → re-runs are idempotent.
- Development database after also importing the saved JobStreet sample:
  40 Jobs / 73 Listings — jobstreet 30, other 37, indeed 4, maukerja 1, ricebowl 1.
  Job field completeness: location 40/40, description 40/40, salary 19/40, employmentType 36/40,
  active 40/40. Listing provenance: canonical URL 73/73, external id 36/73, channel 43/43,
  channel job id 43/43, posted text 29/73, salary text 16/73.
- Searches used for SerpApi in this work: 1 verification probe + 1 smoke + 2 persisted runs = **4**
  successful billable searches (free plan 250/month, 50/hour).

## 4. DeepSeek Fetch JobStreet enrichment test

Endpoint and protocol were verified against the DeepSeek API docs and a control request
(`https://example.com/` returned 200 with Markdown). Adapter classification: 200 success, 403
security-policy block, 404 unable to retrieve usable content, 429 rate limit, 402 balance, 401 key,
5xx failed; three consecutive failures stop the run; attempts are recorded in `DetailEnrichedAt`.

Real test over the user's 10 saved JobStreet job URLs (`probe-output\app-smoke\deepseek-jobstreet-smoke.txt`):

- **10 attempted, 2 succeeded (20%), 8 HTTP 404** — below the 70% threshold, therefore
  `Discovery:DeepSeekEnrichment:Enabled` stays **false** in `appsettings.json` by default.
- The two successful pages (job ids 96083213 and 96049324, 4,018 and 4,186 Markdown chars) were saved
  as `probe-output/deepseek/round-03/*.json` and sanitized copies became test fixtures. The Markdown
  template was validated against them: description extraction works, page chrome and
  `Employer questions`/`Company profile`/`Report this job advert` boilerplate are removed, and no
  salary/employment values are invented (none were present). Field completeness on those two
  successful fetches: **description 2/2, salary 0/2, employment type 0/2, location 0/2** — the source
  Markdown did not contain those fields, so they stayed null. Listing-level title/company/location/
  salary text from the discovery record is retained and is not overwritten by enrichment.
- Production-shaped run after importing the saved JobStreet sample into the dev DB
  (`--import-jobstreet-sample`, 30 listings),
  `--enrich-jobstreet --force --limit 10`, output
  `probe-output/app-smoke/deepseek-enrichment-run.txt`:
  **candidates 10, succeeded 1, failed 3, success rate 25%, stopped after 3 consecutive failures**,
  status PartialFailure, `DiscoveryRun.ErrorSummary` records the 404 reason, the stop rule and the
  below-threshold warning. One listing got `DetailContentHash`/`DetailEnrichedAt`, three failed
  listings got `DetailEnrichedAt` (back-off) — no empty value overwrote existing data.
- Billable successful Fetch requests performed in this work: 1 API control + 2 saved samples +
  2 smoke successes + 1 enrichment success = **6 → about $0.0045** at $0.75/1,000 successful
  fetches. Failed 404/403 and timeouts are not billed.
- Consecutive-failure stop means a production run would stop after the first three blocked pages; the
  10-URL test therefore used the diagnostic smoke command to measure the real success rate, and the
  production service was additionally exercised against the imported listings.

## 5. Indeed via DeepSeek Fetch (3 URLs)

Three `malaysia.indeed.com/viewjob?jk=…` URLs taken from the SerpApi result links were tested
(`probe-output/deepseek/round-01/002..004`, and again through the app in
`probe-output/app-smoke/deepseek-indeed-smoke.txt`): **3/3 HTTP 404 (0%)**. No more Indeed detail
work was invested; Indeed relies on the SerpApi description, as decided.

## 6. Offline templates from probe-samples

The three user-saved pages were analyzed offline (no network):

- JobStreet list: one JSON-LD block but only `WebSite` (no `JobPosting`); the job data is
  `window.SEEK_REDUX_DATA` → `$.results.results.jobs` (30 cards) with `id`, `title`, `companyName`,
  `locations[].label`, `salaryLabel`, `listingDate`, `listingDateDisplay`, `teaser`, `workTypes`,
  `classifications`. Template `jobstreet.list.v1.json` uses that embedded JSON plus CSS
  `data-automation` fallbacks; URL `https://my.jobstreet.com/job/{externalId}`. Extracted 30/30
  cards, health true, first card `96431288` / `ADMIN ASSISTANT, WARD ADMINISTRATION` / KPJ Healthcare.
- Indeed list: no JSON-LD/Next data; SSR cards under `div.job_seen_beacon` with `data-jk`,
  `company-name`, `text-location`, salary snippets (16 cards). Template `indeed.list.v1.json`
  extracts 16/16, health true.
- MYFutureJobs list: server-rendered cards/links with `jobId` query; optional experimental
  `myfuturejobs.list.v1.json` (not seeded/operational).
- No saved **detail** pages exist, so JobStreet/Indeed HTML detail templates are marked
  `verified=false`; they were not validated against real detail markup.
- `TemplateDrivenExtractor` (generic JSON/JSON-LD/CSS/regex/constant strategies, hand-written HTML
  DOM, health report) lives in `backend/JobPilot.Application/Discovery/Templates/`; templates are
  hosted JSON files copied to the API output. It is used by the DeepSeek Markdown enrichment
  extractor and is the intended engine for the future browser extension.
- Template tests: 16 tests covering JobStreet/Indeed/MyFutureJobs fixtures, full-sample checks
  (30 JobStreet cards, 16 Indeed cards), missing-field and structure-change health failures,
  JSON-LD detail, synthetic Markdown detail, parser edge cases.

## 7. Build and test results

- `dotnet build JobPilot.slnx --nologo` → **Build succeeded, 0 errors, 22 warnings** (all known
  `NU1902/NU1903` package-vulnerability warnings for the pre-existing Microsoft Identity/EF
  packages; no compiler warnings from the new code).
- `dotnet test backend/JobPilot.Tests/JobPilot.Tests.csproj --nologo` → **Passed: 128, Failed: 0,
  Skipped: 0** (16 s), including the existing Phase 2F tests and the new Google Jobs, DeepSeek and
  template tests (challenge-page detection, consecutive-failure stop, cancellation, key redaction,
  quota stop, 429, idempotent persistence, templates). No automated test calls SerpApi or DeepSeek.
- `dotnet ef migrations has-pending-model-changes` → no changes for SQLite and PostgreSQL.
- PostgreSQL migration application and runtime: **not verified** (no PostgreSQL server).

## 8. Files added/changed

Application/Domain:
- `backend/JobPilot.Domain/Jobs/JobSourceListing.cs` — six new nullable columns.
- `backend/JobPilot.Application/Discovery/GoogleJobsContracts.cs` (new), `GoogleJobsDiscoveryService.cs`
  (new), `JobSourceUrlMapper.cs` (new), `RelativePostedAtParser.cs` (new).
- `backend/JobPilot.Application/Discovery/JobStreetEnrichmentContracts.cs` (new), `JobListingNormalizer.cs`
  (tracking-parameter cleanup; K/M salary suffixes), `backend/JobPilot.Application/Discovery/Templates/`
  (new template engine, 7 files).

Infrastructure:
- `backend/JobPilot.Infrastructure/Discovery/DiscoveryOptions.cs`, `SerpApiGoogleJobsAdapter.cs`,
  `JobDiscoveryRepository.GoogleJobs.cs`, `DeepSeekFetchClient.cs`,
  `JobStreetEnrichmentStore.cs`, `TemplateDrivenJobDetailExtractor.cs` (all new);
  `JobDiscoveryRepository.cs` made `partial`; `DependencyInjection.cs` registrations/options;
  `backend/JobPilot.Infrastructure/Discovery/Templates/*.json` (4 new);
  `JobPilot.Infrastructure.csproj` (copy templates to output).

Migrations and model snapshots:
- `backend/JobPilot.Migrations.Sqlite/Migrations/20261212061549_AddGoogleJobsDiscoveryAndEnrichment.*`
- `backend/JobPilot.Migrations.PostgreSql/Migrations/20261212061558_AddGoogleJobsDiscoveryAndEnrichment.*`
- both `JobPilotDbContextModelSnapshot.cs` files updated.

API:
- `backend/JobPilot.API/Program.cs` — manual commands `--serpapi-account`,
  `--google-jobs-smoke`, `--google-jobs-run`, `--deepseek-fetch-smoke`,
  `--import-jobstreet-sample`, `--enrich-jobstreet`.
- `backend/JobPilot.API/appsettings.json` — non-secret Discovery/SerpApi/DeepSeek settings and
  `System.Net.Http.HttpClient` log level `Warning`.
- `backend/JobPilot.API/JobPilot.API.csproj` — copies templates to output.

Tests/fixtures:
- `GoogleJobsAdapterTests.cs`, `GoogleJobsPersistenceTests.cs`, `DeepSeekEnrichmentTests.cs`,
  `DiscoveryMappingTests.cs`, `DiscoveryTestSupport.cs`, `TemplateExtractorTests.cs` (new);
  `GlobalDiscoveryTests.cs` updated (now 7 seeded sources).
- `backend/JobPilot.Tests/Fixtures/` — sanitized SerpApi response, real JobStreet Markdown samples,
  sanitized JobStreet/Indeed/MyFutureJobs list excerpts.

Docs/tooling:
- `docs/architecture/serpapi-google-jobs-and-deepseek-enrichment.md` (new); README current-status
  and configuration notes; `docs/architecture/phase-2f-global-job-discovery.md` follow-up note;
  `.gitignore` entries keeping raw browser-saved pages (personal/session data) out of git.
- `tools/probe/Invoke-SerpApiProbe.ps1`, `Invoke-DeepSeekFetchProbe.ps1`,
  `tools/analysis/AnalyzeSamples.cs`, `QueryJobDb.cs`, URL lists; `probe-output/` evidence.

## 9. Security audit

- User Secrets contain exactly `SerpApi:ApiKey` (64 chars) and `DeepSeek:ApiKey` (35 chars); names
  were verified without printing values. No key was added to code, appsettings, tests, docs, logs,
  `DiscoveryRun` rows or probe output.
- A repository-wide scan of every non-`bin`/`obj` file for the actual key values found **0 files**.
  Smoke/run logs contain **0** `api_key=` occurrences; all stored run summaries were checked.
- `SecretRedaction` strips `api_key=`, bearer tokens and the configured key from messages; the
  SerpApi adapter never includes the request URL in exceptions, and HttpClient logging is lowered to
  `Warning`.
- No committed key was found in tracked files; git history was not rewritten.
- The user-saved Indeed page contains the user's email, an Indeed CSRF token and logged-in state.
  Raw saved pages are therefore **not committed** (`.gitignore` excludes `probe-samples/**/*.html`
  and resource folders); only sanitized excerpts are fixtures.

## 10. Known limitations and next steps

- PostgreSQL migration application/runtime is unverified (no server).
- No scheduled worker: Google Jobs discovery and enrichment are manual commands; a scheduler can be
  added once daily run windows are approved.
- The sampled Google Jobs page contained no JobStreet apply links, so live JobStreet grouping is not
  demonstrated end-to-end with real SerpApi data (it is covered by unit/persistence tests); Indeed
  links were present and persisted.
- DeepSeek Fetch can retrieve only a minority of live JobStreet pages (2/10). Enrichment stays
  disabled by default; retry after the site/fetch provider behavior changes or with per-page
  diagnostics. Detail HTML templates cannot be verified without saved detail pages.
- Salted JSON-LD/embedded-state paths are versioned (`jobstreet.list.v1`, `indeed.list.v1`); if a
  page changes, re-run the offline analyzer/tests, bump the template version, and confirm health.
- Recommended next steps: enable a scheduler for Google Jobs (within quota), add more search
  keywords, monitor `DiscoveryRun` quota/failure summaries, and use the template extractor for a
  future browser extension/replay path.
