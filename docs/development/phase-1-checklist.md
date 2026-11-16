# Phase 1 checklist

## Completed in this change

- [x] Inspected the existing solution, project files, tree, and tool availability before structural edits.
- [x] Preserved the original console starter and added API, Application, Domain, and Infrastructure projects under `backend/`.
- [x] Added the React + TypeScript + Vite shell, Tailwind Vite plugin, routing preparation, API helper, shared API types, and environment example.
- [x] Configured Identity user and role services, HTTP-only cookie settings, and API anti-forgery validation preparation.
- [x] Centralized EF Core SQLite/PostgreSQL provider selection without creating a schema or migrations.
- [x] Added development OpenAPI JSON and Swagger UI; only infrastructure endpoints are exposed.
- [x] Added architecture, API contract, setup, configuration, and status documentation.
- [x] Added ignore rules for build output, dependencies, local databases, secrets, and IDE files.

## Verification results

- [x] `dotnet restore JobPilot.slnx` completed successfully.
- [x] `dotnet build JobPilot.slnx --no-restore -m:1` succeeded with 0 warnings and 0 errors.
- [x] Started the API in Development and confirmed `/api/v1/health` and `/api/v1/security/csrf-token` returned HTTP 200.
- [x] Confirmed `/openapi/v1.json` returned OpenAPI 3.1.1 with only the implemented health and CSRF endpoints, and a cookie security scheme.
- [x] Confirmed `/swagger/index.html` returned HTTP 200.
- [x] Confirmed a state-changing API request without a token returns 400; with the issued token it passes anti-forgery validation (the intentionally unimplemented route then returns 404).
- [x] Searched configuration and documentation for credential-like values; only safe local defaults and explicit placeholders were present.
- [ ] Frontend install/build/server checks could not run: Node 24 is present but `npm` is not installed or on PATH; no lockfile was generated.
- [ ] Git status could not be checked: this folder has no Git repository metadata.

## Pending / later phase

- [ ] Install frontend dependencies and generate a lockfile on a machine with npm/network access.
- [ ] Configure User Secrets locally; verify secure deployment secrets and HTTPS termination.
- [ ] Add provider-aware migrations and a database connectivity check when the schema is designed.
- [ ] Seed Admin/User roles and implement registration, invitation codes, login, logout, and authorization policies in the authentication phase.
- [ ] Implement business use cases, per-user ownership checks, and shared job listings in later phases.
- [ ] Create or connect the Git repository; this workspace currently has no `.git` metadata.
