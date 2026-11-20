# JobPilot

JobPilot is a small, multi-user job-intelligence platform foundation. Shared job listings and isolated personal data are planned for later phases; this phase establishes the frontend/backend boundary and development architecture.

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

Development defaults to SQLite at `backend/JobPilot.API/App_Data/jobpilot.db`. For backend secrets use `dotnet user-secrets init --project backend/JobPilot.API` and `dotnet user-secrets set "ConnectionStrings:Default" "..." --project backend/JobPilot.API`. Deployment configuration comes from environment variables or a managed secret store, for example `Database__Provider=PostgreSQL`, `ConnectionStrings__Default`, and `AllowedHosts` set to the deployed hostname. The checked-in production example uses placeholders only.

## Current status

Phase 1 sets up solution structure, Identity/EF Core registration, centralized provider selection, cookie and anti-forgery defaults, an API liveness endpoint, OpenAPI/Swagger, and a minimal React shell. No job sources, matching, invitations, login UI, personal data, or business schema are implemented. No migrations have been created. The original console starter remains unchanged.

Phase 2C adds the authentication frontend: Login (`/login`), invitation Registration (`/register`), and a minimal authenticated placeholder (`/`). Session state is restored from the HttpOnly `JobPilot.Auth` cookie through `GET /api/v1/auth/me`; no tokens are stored in browser storage. The centralized API client (`frontend/src/services/api.ts`) sends credentials, attaches `X-XSRF-TOKEN` to state-changing requests, and discards the in-memory CSRF token whenever the signed-in identity changes.

Phase 2D.2 adds the Admin dashboard at `/admin`. It is shown only when `/auth/me` reports the `Admin` role (the backend still authorizes every request); User accounts see an access-denied page. It displays invitation capacity, a paginated invitation list with lifecycle status, invitation generation with an optional 1–30 day expiry, and confirmed revocation of unused invitations. A generated plaintext code is kept only in the generation dialog's component state, shown once, and discarded when the dialog closes or the page is left; it is never written to browser storage or logged. User management is not implemented.

## Project documents

- [Product & Technical Proposal](docs/product/jobpilot-product-technical-proposal.md) — product intent, confirmed decisions, proposed designs, pending questions, data boundaries, roadmap, and implementation status.
- [Phase 2 development prompt](docs/development/phase-2-identity-data-foundation-prompt.md) — bounded execution brief for Identity, migrations, roles, login/logout, invitations, and security verification.
- [Solution architecture](docs/architecture/solution-architecture.md) — technical layers and system boundaries.
- [API contract guidelines](docs/api/api-contract-guidelines.md) — REST/JSON and OpenAPI conventions.
- [Phase 1 checklist](docs/development/phase-1-checklist.md) — Phase 1 implementation and verification record.

See [solution architecture](docs/architecture/solution-architecture.md), [API contract guidelines](docs/api/api-contract-guidelines.md), and [Phase 1 checklist](docs/development/phase-1-checklist.md).
