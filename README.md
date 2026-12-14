# JobPilot

JobPilot is a small, invitation-only, multi-user job-intelligence platform for the Malaysian job market. It has invitation-based authentication, an Admin dashboard, a private Search Profile per user, and a shared global job catalogue. The catalogue is filled by polite direct crawlers (Hiredly, Ricebowl/MauKerja) and a SerpApi Google Jobs channel. Job browsing and personal matching are not built yet.

## Current status

As of 2026-12-14: `dotnet build` succeeds and **194/194 backend tests pass**. Frontend tests were not run on that date.

- **Done:** Phase 1 foundation; authentication, invitations and Admin dashboard (Phase 2A–2D.3); Search Profile API and page (2E.1–2E.3); global job model (2F); SerpApi Google Jobs channel; direct crawlers and scheduler (2G).
- **Off by default:** every job source and the 12:00/18:00 scheduler. Enable them explicitly (see below).
- **Not implemented:** MYFutureJobs (browser-only site), direct JobStreet/Indeed crawling (blocked by Cloudflare), job browse API/UI, matching.
- **Not verified:** PostgreSQL migrations and runtime; long-running scheduler stability.

Full status, source table, commands and roadmap: **[docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md)**. Release history: [CHANGELOG.md](CHANGELOG.md).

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

The connection string must be set: without it the EF design-time factory targets a temporary `design.db` instead of the development database. PostgreSQL uses `backend/JobPilot.Migrations.PostgreSql` with `--provider PostgreSQL` (not yet verified against a PostgreSQL server).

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

Node does not read the Windows certificate store by default, so the proxy rejects the ASP.NET Core development certificate with a `self-signed certificate` error (HTTP 502 in the browser). After `dotnet dev-certs https --trust`, start Vite with Node's system CA store enabled:

```powershell
$env:NODE_OPTIONS = "--use-system-ca"; npm run dev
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
