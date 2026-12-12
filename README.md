# JobPilot

JobPilot is a small, multi-user job-intelligence platform foundation. The backend includes the identity foundation, private Search Profile API, and the shared Job Domain persistence/discovery foundation. User-facing job workflows and operational source collection remain future work.

## Technology

- Frontend: React, TypeScript, Vite, Tailwind CSS, React Router
- Backend: C#, .NET 10, ASP.NET Core Web API, ASP.NET Core Identity, EF Core
- Database: SQLite for development, PostgreSQL for production
- API: REST/JSON, runtime OpenAPI, Swagger UI in Development
- Architecture: single-repository modular monolith

## Prerequisites

- .NET 10 SDK
- Node.js 20.19+ or 22.12+ and npm

## Run locally

Backend (from the repository root):

```powershell
dotnet run --project backend/JobPilot.API
```

The API listens at `https://localhost:7241` and `http://localhost:5241` when started with its Development launch profile. OpenAPI JSON is at `https://localhost:7241/openapi/v1.json`; Swagger UI is at `https://localhost:7241/swagger`. The platform liveness endpoint is `/api/v1/health`.

Frontend (in a second terminal):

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

## Configuration and secrets

Development defaults to SQLite at `backend/JobPilot.API/App_Data/jobpilot.db`. For backend secrets use `dotnet user-secrets init --project backend/JobPilot.API` and `dotnet user-secrets set "ConnectionStrings:Default" "..." --project backend/JobPilot.API`. Discovery secrets use the fixed names `SerpApi:ApiKey` and `DeepSeek:ApiKey` (User Secrets in development, environment variables `SerpApi__ApiKey` / `DeepSeek__ApiKey` in production); they are never written to appsettings, logs, errors or probe output. Deployment configuration comes from environment variables or a managed secret store, for example `Database__Provider=PostgreSQL`, `ConnectionStrings__Default`, and `AllowedHosts` set to the deployed hostname. The checked-in production example uses placeholders only.

## Current status

Phase 1 established the solution structure, Identity/EF Core registration, provider selection, cookie and anti-forgery defaults, API liveness, OpenAPI/Swagger, and a minimal React shell. Phase 2A/B added provider-specific Identity and invitation migrations plus the backend authentication and invitation APIs; SQLite migration application is verified, while PostgreSQL runtime application remains unverified. At the end of Phase 2A/B, shared job persistence, matching, and user-owned job records were not implemented; Phase 2F later added the shared job persistence foundation, with collection adapters still disabled. The original console starter remains unchanged.

Phase 2C adds the authentication frontend: Login (`/login`), invitation Registration (`/register`), and a minimal authenticated placeholder (`/`). Session state is restored from the HttpOnly `JobPilot.Auth` cookie through `GET /api/v1/auth/me`; no tokens are stored in browser storage. The centralized API client (`frontend/src/services/api.ts`) sends credentials, attaches `X-XSRF-TOKEN` to state-changing requests, and discards the in-memory CSRF token whenever the signed-in identity changes.

Phase 2D.2 adds the Admin dashboard at `/admin`. It is shown only when `/auth/me` reports the `Admin` role (the backend still authorizes every request); User accounts see an access-denied page. It displays invitation capacity, a paginated invitation list with lifecycle status, invitation generation with an optional 1–30 day expiry, and confirmed revocation of unused invitations. A generated plaintext code is kept only in the generation dialog's component state, shown once, and discarded when the dialog closes or the page is left; it is never written to browser storage or logged. User management is not implemented.

Phase 2D.3 hardens the frontend dialogs. `Modal` uses the native `<dialog>` element with `showModal()`, so the rest of the page is inert while a dialog is open; focus moves into the dialog, Tab/Shift+Tab wrap inside it, Escape is handled only by the topmost dialog, and focus returns to the opener on close. The generated-invitation result view can be closed only with **Done** (not Escape or a backdrop click), warns before a page reload while the code is shown, and selects the code for manual copying when the Clipboard API is unavailable or denied. If a create request fails without a clear outcome (lost response or 5xx), the Admin is told to check the invitation list before trying again; the request is never retried automatically.

Phase 2D.3 adds backend security hardening. See [Admin operations](docs/security/admin-operations.md) for first-Admin Bootstrap and Recovery commands, password rules, login limiting, trusted proxy requirements, session invalidation timing, and the remaining PostgreSQL verification task. Frontend Phase 2D.3 hardening is separate; Phase 2 remains incomplete until that work and PostgreSQL deployment checks are complete.

Phase 2E.1 adds the authenticated Search Profile API (`GET` and full-replacement `PUT` at `/api/v1/search-profile`) with one profile per user and five child collections. SQLite migration application was verified against a new disposable database; PostgreSQL migration generation and model snapshot checks passed, but PostgreSQL migration application was not executed and remains unverified. Migrations are applied explicitly; API startup does not create or update the schema. Phase 2 remains **INCOMPLETE** until remaining frontend and PostgreSQL deployment-readiness work is complete.

Phase 2F adds the global `Job`, `JobSource`, `JobSourceListing`, and `DiscoveryRun` schema, source provenance, deterministic normalization, conservative cross-source deduplication, and an internal discovery service. Four source placeholders are seeded disabled. No HTTP discovery endpoint, scheduled worker, operational adapter, or frontend job workflow is included. Both provider migrations and model snapshots are generated; SQLite migration/schema behavior is covered by the backend tests, while PostgreSQL migration application/runtime remain unverified. See [Global Job Domain and Discovery](docs/architecture/phase-2f-global-job-discovery.md).

A bounded probe of JobStreet Malaysia and Indeed Malaysia on 2026-12-09 found both blocked by Cloudflare HTTP 403 edge challenges for a plain `HttpClient` (including a .NET 10 confirmation run), so no operational adapter, extraction template, keyword schema, or migration was added. Raw samples and the per-source reports are under [`probe-output/`](probe-output/probe-summary.md).

The SerpApi/DeepSeek phase adds Google Jobs discovery through SerpApi (one `Job` per Google result, one `JobSourceListing` per application link attributed to JobStreet/Indeed/Hiredly/Ricebowl/MauKerja/other), DeepSeek Fetch enrichment for JobStreet details (disabled by default: only 2 of 10 sampled JobStreet pages were retrievable), a minimal `JobSourceListing` provenance/enrichment schema change with SQLite and PostgreSQL migrations, and offline versioned templates plus a generic `TemplateDrivenExtractor` built from the saved pages. SerpApi and DeepSeek keys are User Secrets/environment variables only. PostgreSQL migration application remains unverified and no scheduler is added yet; discovery/enrichment are manual commands. See [SerpApi Google Jobs and DeepSeek enrichment](docs/architecture/serpapi-google-jobs-and-deepseek-enrichment.md) and the [implementation report](docs/development/serpapi-google-jobs-deepseek-report.md).

Phase 2G adds polite direct crawlers for Hiredly (list pages) and Ricebowl/MauKerja (one shared adapter, job sitemaps with a `lastmod` window), versioned verified templates, incremental re-crawls, template health checks, Ricebowl↔MauKerja shared-id linking, a SerpApi aggregator-link filter, and a `BackgroundService` scheduler for 12:00/18:00 Asia/Kuala_Lumpur that is **off by default**. One request at a time per host with 3–6 s gaps, ≤150 requests per source per run, and a run stops on 401/403/429, challenge or login pages; nothing bypasses a block. MYFutureJobs was probed and is not implemented (browser-rendered SPA). All sources stay seeded disabled; enable one with `dotnet run -- --discovery-source --code hiredly --enable` and run with `dotnet run -- --discovery-run-all` (from `backend/JobPilot.API`). PostgreSQL migration application remains unverified. See [Phase 2G direct sources and scheduler](docs/architecture/phase-2g-direct-sources-and-scheduler.md) and the [implementation report](docs/development/phase-2g-direct-sources-report.md).

## Project documents

- [Product & Technical Proposal](docs/product/jobpilot-product-technical-proposal.md) — product intent, confirmed decisions, proposed designs, pending questions, data boundaries, roadmap, and implementation status.
- [Phase 2 development prompt](docs/development/phase-2-identity-data-foundation-prompt.md) — bounded execution brief for Identity, migrations, roles, login/logout, invitations, and security verification.
- [Solution architecture](docs/architecture/solution-architecture.md) — technical layers and system boundaries.
- [Phase 2F Global Job Domain and Discovery](docs/architecture/phase-2f-global-job-discovery.md) — shared job schema, ingestion rules, provider migrations, and source status.
- [Phase 2G Direct sources and scheduler](docs/architecture/phase-2g-direct-sources-and-scheduler.md) — Hiredly/Ricebowl/MauKerja crawlers, politeness rules, aggregator filter, scheduler.
- [SerpApi Google Jobs and DeepSeek enrichment](docs/architecture/serpapi-google-jobs-and-deepseek-enrichment.md) — discovery channel, source attribution, schema changes, quota/secret handling, templates, and manual commands.
- [SerpApi/DeepSeek implementation report](docs/development/serpapi-google-jobs-deepseek-report.md) — actual API smoke/run results, DeepSeek success rates, templates and build/test evidence.
- [API contract guidelines](docs/api/api-contract-guidelines.md) — REST/JSON and OpenAPI conventions.
- [Phase 1 checklist](docs/development/phase-1-checklist.md) — Phase 1 implementation and verification record.

See [solution architecture](docs/architecture/solution-architecture.md), [API contract guidelines](docs/api/api-contract-guidelines.md), and [Phase 1 checklist](docs/development/phase-1-checklist.md).
