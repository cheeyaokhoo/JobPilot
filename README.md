# JobPilot

JobPilot is an invitation-only job search workspace for the Malaysian job market. It brings listings from multiple sources into a shared catalogue and gives each member a private workspace for deciding which jobs to pursue, tracking applications and reviewing new recommendations.

## Key features

| Feature | What you can do |
| --- | --- |
| Job Explorer | Search and filter a shared catalogue, see source and freshness information, and follow available application links. |
| Search Profile and Recommendations | Set role, location, salary and skills preferences and generate recommendations with score breakdowns. Rule-based matching works without an AI provider. |
| My Jobs | Save or ignore listings, add private notes, track application progress and record interviews. |
| Daily Digest | Opt in to review ranked picks and revisit past digests when server scheduling is enabled. |
| Commute and company context | Configure a private commute origin. On-demand estimates and route previews depend on Google Maps configuration. Linked company pages show available reports. Live company research is disabled by default and awaits source clearance. |
| Invitation administration | Issue and revoke unused invitations, monitor account capacity and onboard members through single-use codes. |

## Product preview

![Job Explorer desktop view with filters, a job list and a listing detail panel](docs/development/explorer-desktop.png)

*Job Explorer during local development acceptance.* [More desktop and mobile views](docs/development/phase-3-acceptance.md#corrections-and-cleanup)

## Stack and architecture

| Layer | Technology |
| --- | --- |
| Web client | React 19, TypeScript 7, Vite 8, Tailwind CSS 4 and React Router 7 |
| API | C# and .NET 10, ASP.NET Core Web API, REST/JSON and development OpenAPI/Swagger |
| Identity | ASP.NET Core Identity, HttpOnly session cookies, role-based access and anti-forgery validation |
| Persistence | EF Core 10, SQLite for local development and PostgreSQL for production, with separate provider migrations |
| Production packaging | Framework-dependent ASP.NET Core publish for IIS, serving the built React app and API from one HTTPS origin |

The backend is a modular monolith. The API coordinates application use cases, the domain holds business models, and infrastructure handles persistence and provider integrations. Job listings and their source records are shared. Profiles, notes, application records, commute origins and digests are scoped to the authenticated user on the server.

Discovery adapters normalize listings, retain source evidence and deduplicate supported cross-source matches. Ingestion is configured separately from the web UI. The code includes direct adapters for Hiredly, Ricebowl and MauKerja and a SerpApi Google Jobs channel.

| Path | Contents |
| --- | --- |
| [frontend/](frontend/) | React client and Vitest tests |
| [backend/](backend/) | API, application, domain and infrastructure projects, provider migrations and backend tests |
| [scripts/](scripts/) | Publish and local PostgreSQL verification scripts |
| [docs/](docs/) | Product, architecture, API, deployment and development records |

## Getting started

Use the .NET 10 SDK, a compatible 10.0.x `dotnet-ef` CLI, and Node.js 24.15 or newer on the 24.x line with npm. The commands below use PowerShell.

1. From the repository root, trust the development HTTPS certificate and apply SQLite migrations. For an existing local database, stop the API and back up the database and its WAL/SHM files first.

   ```powershell
   dotnet dev-certs https --trust
   $dbDirectory = Join-Path $PWD 'backend/JobPilot.API/App_Data'
   New-Item -ItemType Directory -Force -Path $dbDirectory | Out-Null
   $env:Database__Provider = 'Sqlite'
   $env:ConnectionStrings__Default = "Data Source=$(Join-Path $dbDirectory 'jobpilot.db')"
   dotnet ef database update --project backend/JobPilot.Migrations.Sqlite --startup-project backend/JobPilot.API --context JobPilotDbContext -- --provider Sqlite
   ```

2. In the same terminal, create the first Admin with the interactive password prompt, then start the API.

   ```powershell
   dotnet run --project backend/JobPilot.API -- --bootstrap-admin --email admin@example.com
   dotnet run --project backend/JobPilot.API
   ```

   The Development profile serves HTTPS at `https://localhost:7241`, with Swagger UI at `/swagger`, OpenAPI JSON at `/openapi/v1.json` and liveness at `/api/v1/health`.

3. In a second terminal at the repository root, start Vite and open the URL it prints, usually `http://localhost:5173`.

   ```powershell
   Set-Location frontend
   npm ci
   npm run dev
   ```

   Vite proxies `/api` to the HTTPS backend. For a certificate-related proxy error on Windows, see the [Node certificate setup](docs/PROJECT_STATUS.md#node-certificate-setup). Sign in with the bootstrapped Admin account and use `/admin` to issue an invitation for a regular test account. A new database starts with an empty job catalogue and disabled source records.

## Configuration

- **Local API.** Use ASP.NET Core User Secrets or process environment variables for private settings. The EF CLI reads `ConnectionStrings__Default` to target the application database. Apply migrations explicitly for both providers.
- **Local frontend.** See [`.env.example`](frontend/.env.example) for public Vite settings. Set `VITE_API_PROXY_TARGET` in the shell before starting Vite to override its default proxy target. Keep backend keys out of client configuration.
- **Optional integrations.** Discovery and digest schedulers, AI matching, Maps and company research are off by default. Discovery also has database-level source switches. See the [discovery design](docs/architecture/phase-2g-direct-sources-and-scheduler.md) and [operator notes](docs/PROJECT_STATUS.md#8-运维须知) for controls.
- **Production.** Set PostgreSQL, the database connection, allowed hosts and persistent, certificate-protected Data Protection storage through private host configuration. The [deployment guide](docs/deployment/monsterasp-deployment-guide.md) covers publishing, the clean-start database and hosted verification.

## Testing and verification

Run from the root for the backend and from `frontend/` for the client.

| Check | Command |
| --- | --- |
| Solution build | `dotnet build JobPilot.slnx` |
| Backend tests | `dotnet test backend/JobPilot.Tests` |
| Frontend tests | `npm test` |
| Frontend type check and build | `npm run build` |

The [local production rehearsal](docs/development/phase-9b-production-readiness.md) recorded 637 backend and 493 frontend tests passing, with 131 separate PostgreSQL test executions. The [deployment preparation record](docs/development/phase-9c-preparation.md) documents later focused checks. Follow the [database isolation instructions](AGENTS.md#disposable-database-isolation) for integration runs.

## Current status

JobPilot is in the **smoke-testing stage**. The latest repository record documents a host startup blocker after the first deployment.

| Area | Status |
| --- | --- |
| Core MVP development | Complete. Core workflows passed local development acceptance. |
| Initial production deployment | First upload and database initialization completed, as reported by the owner. Hosted startup encountered an IIS 500.30 error during certificate import. |
| Smoke testing | In progress. Hosted checks are blocked on a verified healthy startup. The certificate-handling correction passed focused local checks. |
| Final production verification | Pending. Verify hosted HTTPS and PostgreSQL access, sign-in and invitations, private data isolation, deep-link refresh and Data Protection persistence after recycle. |
| First stable release | Pending. |

Live company research, paid integrations and unattended schedules are outside the initial smoke test. Direct JobStreet and Indeed crawling and MYFutureJobs ingestion are unavailable. [Deployment evidence](docs/development/phase-9c-preparation.md) · [Hosted smoke checklist](docs/deployment/monsterasp-deployment-guide.md)

## Documentation

- [Product proposal](docs/product/jobpilot-product-technical-proposal.md) and [solution architecture](docs/architecture/solution-architecture.md)
- [API contract guidelines](docs/api/api-contract-guidelines.md) and [feature contracts](docs/api/)
- [Admin operations](docs/security/admin-operations.md) and [deployment guide](docs/deployment/monsterasp-deployment-guide.md)
- [Development history](docs/development/development-history.md) and [changelog](CHANGELOG.md)

## Contributors and acknowledgements

JobPilot was built through a **human-led, multi-AI-assisted software engineering workflow**. Chee Yao Khoo owns the project and makes the final decisions on scope, design, acceptance and deployment.

| Contributor | Role and contribution |
| --- | --- |
| Chee Yao Khoo | Project owner and maintainer. Product design, software development, technical decisions, testing and deployment. |
| OpenAI GPT / Codex | Assisted with system architecture, backend implementation, debugging, technical planning and development coordination. [GitHub identity](https://github.com/apps/chatgpt-codex-connector) |
| Anthropic Claude | Assisted with frontend implementation, UI/UX and integration testing. [GitHub identity](https://github.com/claude) |
| DeepSeek | Assisted with technical research, job-data discovery and investigation of crawling and enrichment approaches. [GitHub identity](https://github.com/deepseek-ai) |
