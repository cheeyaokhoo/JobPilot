# JobPilot

JobPilot is a small, invitation-only, multi-user job-intelligence platform for the Malaysian job market. It has invitation-based authentication, an Admin dashboard, a private Search Profile per user, and a shared global job catalogue. The catalogue is filled by polite direct crawlers (Hiredly, Ricebowl/MauKerja) and a SerpApi Google Jobs channel. Signed-in users can browse the shared catalogue in Job Explorer (`/jobs`). In My Jobs (`/my-jobs`) they can save and ignore jobs, keep private notes, track application status and record interviews. Personal matching is available at `/recommendations` and through the backend API.

## Current status

**Phase 9B local readiness passed. Cloud deployment remains blocked.** PostgreSQL 17.12 passed fresh migrations, staged upgrades and a separate 131-test lane. The ordinary suites passed 637 backend and 493 frontend tests. Production serves React and the API on one HTTPS origin. Development keeps Vite and SQLite. See [results](docs/development/phase-9b-production-readiness.md), [architecture](docs/architecture/phase-9-deployment-architecture.md) and [operator guide](docs/deployment/monsterasp-deployment-guide.md).

From PowerShell 7, run `./scripts/Publish-JobPilot.ps1 -Output "$HOME/JobPilotPackages/phase9b-$(Get-Date -Format yyyyMMddHHmmss)"` for a new framework-dependent IIS package. Production requires explicit hosts, PostgreSQL and persistent private Data Protection configuration. Do not deploy before the host gates are cleared.

**Phase 8 — COMPLETE: SQLite Development Acceptance**

[Phase 8D acceptance](docs/development/phase-8-acceptance.md) covers scheduled generation in isolated SQLite, two Chrome sessions and 1,130 passing tests. Development SQLite is verified through AddDailyDigest (14 migrations). Scheduling remains off. Production deployment is blocked pending Phase 9 verification.

[Phase 8C Daily Digest frontend](docs/api/phase-8c-daily-digest-frontend.md) adds `/daily-digest`, now the default page after sign-in. It covers onboarding and the on/off setting, every server status, server-directed Waiting checks and Preparing polling, To review / All jobs with published snapshots and current listings, previous Digests, and on-demand Digest commutes. 492 frontend tests pass. It was checked in a browser against the real API on a migrated disposable copy.

[Phase 8B Daily Digest backend](docs/development/phase-8b-backend.md) passed offline verification with 635 backend tests. The [API handoff](docs/api/phase-8-daily-digest-contract.md) covers settings, today's report, history and manual commute. DailyDigest:SchedulerEnabled defaults to false. Use a migrated disposable database for integration.

[Phase 7D acceptance](docs/development/phase-7-acceptance.md) is complete for offline SQLite development with 618 backend and 445 frontend tests, including a full frontend rerun at lower parallelism. Two signed-in accounts exercised the application with simulated provider HTTP responses. The upgrade rehearsal linked 130 jobs to 89 companies. The actual SQLite migration passed with the same counts and unchanged historical data. Live research remains blocked by source clearance. Follow [disposable database safeguards](AGENTS.md) before integration.

[Phase 7B company intelligence](docs/development/phase-7b-backend.md) adds an authenticated [backend API](docs/api/phase-7-company-intelligence-contract.md). The new code requires the provider-specific AddCompanyIntelligence migration before using job queries. Use a disposable migrated database for integration. The development database now includes migration 20261216160835_AddCompanyIntelligence. Research defaults off with no approved production sources. Startup never applies migrations. The [company intelligence frontend](docs/api/phase-7c-company-intelligence-frontend.md) adds `/companies/{companyId}`, linked from job details only when the backend supplies a company ID; research starts only from an explicit click.

[Phase 6 acceptance](docs/development/phase-6-acceptance.md) is **complete for SQLite development**. Live Matrix, route preview, Google Maps rendering, replay and cleanup passed. The Phase 6 checkpoint was AddCommuteIntelligence. All 999 regression tests passed. Production remains blocked pending PostgreSQL runtime and deployment verification.

[Commute settings and calculations](docs/api/phase-6c-commute-intelligence-frontend.md) and the [route preview integration](docs/api/phase-6d-route-preview-frontend.md) use [POST-only route delivery](docs/api/phase-6-commute-intelligence-contract.md). Maps, preview and scheduling remain disabled. Live retesting needs separate approval.
[Phase 5 acceptance](docs/development/phase-5-acceptance.md) passed for SQLite development on 2026-12-15. All **541 backend and 293 frontend tests** passed. The development database was backed up and upgraded to `AddPersonalMatching`. Other databases require the corresponding provider-specific migration before using matching. Startup never applies migrations.

The [Recommendations page](docs/api/phase-5c-personal-matching-frontend.md) shows progress, cancellation, evidence and score breakdowns, filters and personal actions. The [matching API](docs/api/phase-5-personal-matching-contract.md) defaults to rule-based scoring. One approved live batch of five synthetic jobs verified Hybrid results in Chrome. PostgreSQL runtime verification remains mandatory before production deployment.

[Phase 4 acceptance](docs/development/phase-4-acceptance.md) passed on SQLite on 2026-12-15. All **459 backend and 238 frontend tests** passed, along with both builds and TypeScript checks. The local development database was backed up and migrated to `AddPersonalJobs`. Other databases need the [provider-specific upgrade](docs/architecture/phase-4-personal-job-management.md) before using Job Explorer or My Jobs. PostgreSQL runtime and concurrency checks remain open before deployment.

- **Done:** Phase 1 foundation; authentication, invitations and Admin dashboard (Phase 2A–2D.3); Search Profile API and page (2E.1–2E.3); global job model (2F); SerpApi Google Jobs channel; direct crawlers and scheduler (2G); Job Explorer API (3B) and page (3C); personal job management API (4B) and My Jobs page (4C); personal matching API (5B) and Recommendations page (5C), and SQLite integration acceptance (5D).
- **Off by default:** live AI matching and the discovery scheduler. Check individual source settings before manual discovery.
- **Not implemented:** MYFutureJobs (browser-only site), direct JobStreet/Indeed crawling (blocked by Cloudflare).
- **Not verified:** hosted PostgreSQL through PgBouncer and long-running scheduler stability.

Full status, source table, commands and roadmap: **[docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md)**. Release history: [CHANGELOG.md](CHANGELOG.md).

## Personal matching configuration

Authenticated manual runs work without AI. `Matching:Enabled` defaults to false. The dedicated chat client reuses `DeepSeek:ApiKey` from User Secrets or `DeepSeek__ApiKey` from the environment. Never put credentials in project files. Keep AI off until live use is approved. Discovery enrichment and scheduling remain independent.

Use the Matching section or environment variables such as `Matching__TimeoutSeconds`. Defaults include Model deepseek-flash, Endpoint https://api.deepseek.com/chat/completions, TimeoutSeconds 30, MaxOutputTokens 3000, Shortlist 40, Target 20, BatchSize 5, Concurrency 2, Capacity 10, MaxRetry 1, CacheDays 7, CooldownMinutes 30, MinimumCoverage 0.5, DailyPerUser 40, DailyGlobal 400 and DailyRequests 80. See [rules, versioning and budget policy](docs/architecture/phase-5-personal-matching.md). Run a single instance.

## Technology

- Frontend: React, TypeScript, Vite, Tailwind CSS, React Router
- Backend: C#, .NET 10, ASP.NET Core Web API, ASP.NET Core Identity, EF Core
- Database: SQLite for development, PostgreSQL for production
- API: REST/JSON, runtime OpenAPI, Swagger UI in Development
- Architecture: single-repository modular monolith

## Prerequisites

- .NET 10 SDK
- Node.js 20.19+ or 22.12+ and npm
- `dotnet-ef` CLI for applying migrations (`dotnet tool install --global dotnet-ef`)

## Run locally

### 1. Apply migrations

Migrations are never applied at API startup. Stop the API and back up `App_Data/jobpilot.db` (with any `-wal`/`-shm` files) before updating an existing database. From the repository root:

```powershell
$env:ConnectionStrings__Default = "Data Source=$PWD\backend\JobPilot.API\App_Data\jobpilot.db"; dotnet ef database update --project backend/JobPilot.Migrations.Sqlite --startup-project backend/JobPilot.API --context JobPilotDbContext -- --provider Sqlite; Remove-Item Env:ConnectionStrings__Default
```

The connection string must be set: without it the EF design-time factory targets a temporary `design.db` instead of the development database. PostgreSQL uses `backend/JobPilot.Migrations.PostgreSql` with `--provider PostgreSQL` (verified locally on PostgreSQL 17.12).

### 2. Create the first Admin

```powershell
dotnet run --project backend/JobPilot.API -- --bootstrap-admin --email admin@example.com
```

The command prompts for the password. See [Admin operations](docs/security/admin-operations.md) for recovery.

### 3. Backend

```powershell
dotnet run --project backend/JobPilot.API
```

The API listens at `https://localhost:7241` and `http://localhost:5241` when started with its Development launch profile. OpenAPI JSON is at `https://localhost:7241/openapi/v1.json`; Swagger UI is at `https://localhost:7241/swagger`. The platform liveness endpoint is `/api/v1/health`.

### 4. Frontend (in a second terminal)

```powershell
cd frontend
npm install
npm run dev
```

Vite serves the frontend locally and proxies `/api` to `https://localhost:7241`. Set `VITE_API_PROXY_TARGET` to override the proxy target. Set `VITE_API_BASE_URL` when the API is hosted at a different origin. Copy `.env.example` to `.env.local` for local overrides. Never put secrets in `VITE_*` values; frontend variables are public.

On Windows, trust the ASP.NET development certificate with `dotnet dev-certs https --trust`. Node 24.8.0 returned proxy errors (502) here with `--use-system-ca`, including when combined with an extra PEM. The following uses only the public certificate as an extra CA for this PowerShell session. Start the API first. Use a fresh PowerShell 7 terminal in `frontend` without `--use-system-ca` or custom CA settings. The API must be serving the matching certificate at https://localhost:7241.

```powershell
dotnet dev-certs https --check --verbose
# Enter the valid development certificate thumbprint shown above.
$thumb = Read-Host 'Development certificate thumbprint'
$cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumb" -ErrorAction Stop
if ($cert.Subject -ne 'CN=localhost' -or !(Test-Path -LiteralPath "Cert:\CurrentUser\Root\$thumb")) { throw 'Check localhost certificate trust' }
$pem = Join-Path $env:TEMP "jobpilot-$([guid]::NewGuid()).pem"
try {
    $cert.ExportCertificatePem() | Set-Content -LiteralPath $pem -Encoding ascii
    $env:NODE_EXTRA_CA_CERTS = $pem
    node -e "fetch('https://localhost:7241/api/v1/health').then(r=>{if(!r.ok)process.exitCode=1})"
    if ($LASTEXITCODE) { throw 'Check the API and certificate' }
    npm run dev
} finally {
    Remove-Item Env:NODE_EXTRA_CA_CERTS -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $pem -ErrorAction SilentlyContinue
}
```

Frontend unit tests use Vitest with jsdom and React Testing Library: `npm test` (from `frontend/`).

### 5. Tests

```powershell
dotnet build JobPilot.slnx
```

```powershell
dotnet test backend/JobPilot.Tests
```

## Job discovery

All job sources are seeded **disabled** and the scheduler is **off** (`Discovery:Scheduler:Enabled = false`). Enable a source, then run discovery manually (from the repository root):

```powershell
dotnet run --project backend/JobPilot.API -- --discovery-source --code hiredly --enable
```

```powershell
dotnet run --project backend/JobPilot.API -- --discovery-run-all --sources hiredly,ricebowl,maukerja --max-requests 20
```

Crawling is polite: one request at a time per host, 3–6 s random gaps, at most 150 requests per source per run, and a run stops on 401/403/429, challenge or login pages. Nothing bypasses a block. The full command list is in [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md#5-目前能用的功能和命令).

## Configuration and secrets

Development defaults to SQLite at `backend/JobPilot.API/App_Data/jobpilot.db`. For backend secrets use `dotnet user-secrets init --project backend/JobPilot.API` and `dotnet user-secrets set "ConnectionStrings:Default" "..." --project backend/JobPilot.API`. Discovery secrets use the fixed names `SerpApi:ApiKey` and `DeepSeek:ApiKey` (User Secrets in development, environment variables `SerpApi__ApiKey` / `DeepSeek__ApiKey` in production); they are never written to appsettings, logs, errors or probe output. Deployment configuration comes from environment variables or a managed secret store, for example `Database__Provider=PostgreSQL`, `ConnectionStrings__Default`, and `AllowedHosts` set to the deployed hostname. The checked-in production example uses placeholders only.

Never commit databases (`*.db`, `App_Data/`), secrets, browser-saved pages under `probe-samples/`, or raw probe responses under `probe-output/`. `.gitignore` covers them.

## History

Phase-by-phase notes. Status changes after each phase are tracked in [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md), not here.

Phase 1 established the solution structure, Identity/EF Core registration, provider selection, cookie and anti-forgery defaults, API liveness, OpenAPI/Swagger, and a minimal React shell. Phase 2A/B added provider-specific Identity and invitation migrations plus the backend authentication and invitation APIs; SQLite migration application is verified, while PostgreSQL runtime application remains unverified. The original console starter remains unchanged.

Phase 2C adds the authentication frontend: Login (`/login`), invitation Registration (`/register`), and a minimal authenticated placeholder (`/`). Session state is restored from the HttpOnly `JobPilot.Auth` cookie through `GET /api/v1/auth/me`; no tokens are stored in browser storage. The centralized API client (`frontend/src/services/api.ts`) sends credentials, attaches `X-XSRF-TOKEN` to state-changing requests, and discards the in-memory CSRF token whenever the signed-in identity changes.

Phase 2D.2 adds the Admin dashboard at `/admin`. It is shown only when `/auth/me` reports the `Admin` role (the backend still authorizes every request); User accounts see an access-denied page. It displays invitation capacity, a paginated invitation list with lifecycle status, invitation generation with an optional 1–30 day expiry, and confirmed revocation of unused invitations. A generated plaintext code is kept only in the generation dialog's component state, shown once, and discarded when the dialog closes or the page is left; it is never written to browser storage or logged. User management is not implemented.

Phase 2D.3 hardens the frontend dialogs. `Modal` uses the native `<dialog>` element with `showModal()`, so the rest of the page is inert while a dialog is open; focus moves into the dialog, Tab/Shift+Tab wrap inside it, Escape is handled only by the topmost dialog, and focus returns to the opener on close. The generated-invitation result view can be closed only with **Done** (not Escape or a backdrop click), warns before a page reload while the code is shown, and selects the code for manual copying when the Clipboard API is unavailable or denied. If a create request fails without a clear outcome (lost response or 5xx), the Admin is told to check the invitation list before trying again; the request is never retried automatically.

Phase 2D.3 also adds backend security hardening. See [Admin operations](docs/security/admin-operations.md) for first-Admin Bootstrap and Recovery commands, password rules, login limiting, trusted proxy requirements, session invalidation timing, and the remaining PostgreSQL verification task. Phase 2 remains **INCOMPLETE** until the PostgreSQL deployment checks are done.

Phase 2E.1 adds the authenticated Search Profile API (`GET` and full-replacement `PUT` at `/api/v1/search-profile`) with one profile per user and five child collections. Phase 2E.2 adds the `/search-profile` page and Phase 2E.3 the matching backend validation ([details](docs/api/phase-2e-search-profile-frontend.md)). SQLite migration application was verified; PostgreSQL migration application remains unverified.

Phase 2F (2026-12-08) adds the global `Job`, `JobSource`, `JobSourceListing`, and `DiscoveryRun` schema, source provenance, deterministic normalization, conservative cross-source deduplication, and an internal discovery service. At that point four source placeholders were seeded disabled and there was no adapter or scheduler. See [Global Job Domain and Discovery](docs/architecture/phase-2f-global-job-discovery.md).

A bounded probe of JobStreet Malaysia and Indeed Malaysia on 2026-12-09 found both blocked by Cloudflare HTTP 403 edge challenges for a plain `HttpClient`, so neither is crawled directly. Reports are under [`probe-output/`](probe-output/probe-summary.md).

The SerpApi/DeepSeek work (2026-12-12) adds Google Jobs discovery through SerpApi (one `Job` per Google result, one `JobSourceListing` per application link attributed to JobStreet/Indeed/Hiredly/Ricebowl/MauKerja/other), DeepSeek Fetch enrichment for JobStreet details (disabled by default: only 2 of 10 sampled JobStreet pages were retrievable), and offline versioned templates plus a generic `TemplateDrivenExtractor`. See [SerpApi Google Jobs and DeepSeek enrichment](docs/architecture/serpapi-google-jobs-and-deepseek-enrichment.md) and the [implementation report](docs/development/serpapi-google-jobs-deepseek-report.md).

Phase 2G (2026-12-12) adds polite direct crawlers for Hiredly (list pages) and Ricebowl/MauKerja (one shared adapter, job sitemaps with a `lastmod` window), versioned verified templates, incremental re-crawls, template health checks, Ricebowl↔MauKerja shared-id linking, a SerpApi aggregator-link filter, and a `BackgroundService` scheduler for 12:00/18:00 Asia/Kuala_Lumpur that is **off by default**. MYFutureJobs was probed and is not implemented (browser-rendered SPA). See [Phase 2G direct sources and scheduler](docs/architecture/phase-2g-direct-sources-and-scheduler.md) and the [implementation report](docs/development/phase-2g-direct-sources-report.md).

## Project documents

- [Project status](docs/PROJECT_STATUS.md) — the single source for phase, source and verification status, commands and roadmap.
- [Changelog](CHANGELOG.md) — phase history with dates.
- [Product & Technical Proposal](docs/product/jobpilot-product-technical-proposal.md) — product intent, confirmed decisions, pending questions, data boundaries and long-term phases.
- [Solution architecture](docs/architecture/solution-architecture.md) — technical layers and system boundaries.
- [Phase 2 identity and data design](docs/architecture/phase-2-identity-data-design.md) and [Phase 2 development prompt](docs/development/phase-2-identity-data-foundation-prompt.md).
- [Authentication and invitation API contract](docs/api/phase-2-authentication-frontend-contract.md) and [Admin operations](docs/security/admin-operations.md).
- [Search Profile frontend](docs/api/phase-2e-search-profile-frontend.md).
- [Phase 2F Global Job Domain and Discovery](docs/architecture/phase-2f-global-job-discovery.md) — shared job schema, ingestion rules and source status.
- [SerpApi Google Jobs and DeepSeek enrichment](docs/architecture/serpapi-google-jobs-and-deepseek-enrichment.md) and its [implementation report](docs/development/serpapi-google-jobs-deepseek-report.md).
- [Phase 2G Direct sources and scheduler](docs/architecture/phase-2g-direct-sources-and-scheduler.md) and its [implementation report](docs/development/phase-2g-direct-sources-report.md).
- [API contract guidelines](docs/api/api-contract-guidelines.md) — REST/JSON and OpenAPI conventions.
- [Phase 1 checklist](docs/development/phase-1-checklist.md) — Phase 1 implementation and verification record.
