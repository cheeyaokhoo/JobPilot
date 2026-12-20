# Solution architecture

## Shape

JobPilot is a single-repository modular monolith. Development uses separate Vite and ASP.NET Core processes. In [production](phase-9-deployment-architecture.md), ASP.NET Core serves the built React client and JSON API together on one HTTPS origin. No microservices, distributed cache, or orchestration layer is introduced.

```text
frontend (React + TypeScript + Vite)
        │ HTTPS, JSON, OpenAPI contract
        ▼
JobPilot.API → JobPilot.Application → JobPilot.Domain
        │
        ▼
JobPilot.Infrastructure → EF Core → SQLite (development) / PostgreSQL (production)
```

## Responsibilities and dependencies

- **JobPilot.API** owns HTTP routing, middleware, cookie/anti-forgery configuration, Problem Details, and OpenAPI. It composes the application and infrastructure layers.
- **JobPilot.Application** is the home for use cases and application services. It may depend on Domain, never on API or Infrastructure.
- **JobPilot.Domain** owns business concepts and rules. It has no infrastructure dependencies; it now includes the shared Job, Job Source, source listing, and discovery run entities alongside Identity and Search Profile concepts.
- **JobPilot.Infrastructure** owns EF Core, Identity persistence, database provider selection, and external integrations. It implements application-facing persistence needs as those needs are defined.
- **frontend** owns the responsive client, shared TypeScript API types, and HTTP service helpers. API shapes come from the contract, not frontend assumptions.

The original `JobPilot/JobPilot.csproj` console starter is retained unchanged alongside the new backend projects so existing material is preserved. New backend work belongs in `backend/`.

## Database strategy

EF Core is the only ORM. `Database:Provider` selects `Sqlite` or `PostgreSQL`; `ConnectionStrings:Default` supplies the connection. Development defaults to SQLite in `backend/JobPilot.API/App_Data/jobpilot.db`. Deployment should set `Database__Provider=PostgreSQL` and `ConnectionStrings__Default` from a secret store or environment variable.

SQLite and PostgreSQL differ in type mapping, collation, identity generation, and supported schema operations. Review provider-specific migrations against both providers; do not assume one provider's generated migration is portable. Provider-specific migrations cover the shared catalogue, Identity and the private workflows through Daily Digest. See the [deployment architecture](phase-9-deployment-architecture.md) and [local PostgreSQL verification](../development/phase-9b-production-readiness.md). Migrations are applied explicitly; API startup does not create or update the schema.

## Authentication and data isolation

ASP.NET Core Identity is registered with `ApplicationUser` and role support. The application cookie is HTTP-only, uses `SameSite=Lax`, and requires HTTPS outside Development. Admin and User roles are provisioned through ASP.NET Core Identity. Authentication uses the HTTP-only application cookie; Admin invitation routes require the Admin role, and state-changing API routes use the anti-forgery header.

The API issues an anti-forgery request token at `GET /api/v1/security/csrf-token`. State-changing `/api` requests must include its value in `X-XSRF-TOKEN`; API requests that omit or fail validation receive a Problem Details 400 response. Personal data access is scoped to the authenticated principal, with no client-supplied owner ID used for authorization.

Phase 2E.1 adds one user-owned Search Profile per Identity user. The schema is `SearchProfiles` plus `SearchKeywords`, `SearchLocations`, `SearchSkills`, `SearchEmploymentTypes`, and `SearchWorkArrangements`. `SearchProfiles.UserId` is a unique foreign key to `AspNetUsers`; each child row references its profile and cascades on deletion. Keyword and skill uniqueness and the employment/work-arrangement selections have database unique indexes; case-insensitive and cross Include/Exclude keyword checks are enforced by API validation. Both Search Profile endpoints scope access to the authenticated principal. The PUT replaces editable scalars and all five collections atomically in a database transaction; the unique owner index is the final guard against duplicate profiles.

Provider-specific `AddSearchProfiles` migrations and snapshots are maintained in `JobPilot.Migrations.Sqlite` and `JobPilot.Migrations.PostgreSql`. Apply migrations explicitly with the corresponding provider project. The [README](../../README.md#getting-started) shows the SQLite setup and the [operator guide](../deployment/monsterasp-deployment-guide.md) covers PostgreSQL. SQLite migration application was verified against a fresh disposable database, including all six tables and the unique owner index. At the Phase 2E checkpoint, PostgreSQL verification covered migration generation and snapshot consistency. Local execution and runtime verification followed in Phase 9B.

Phase 2F adds the shared Global Job Discovery schema and internal application service. See [Global Job Domain and Discovery](phase-2f-global-job-discovery.md) for entity relationships, normalization, conservative cross-source deduplication, source policy review, and current operational limits. At Phase 2F no HTTP discovery endpoint, hosted schedule, or operational source adapter existed; adapters and a scheduler were added later (see the Phase 2G paragraph below). There is still no HTTP discovery endpoint. Both provider migrations and snapshots were generated and report no pending model changes; SQLite schema application is covered by tests. PostgreSQL execution was still open at the Phase 2F checkpoint.

Phase 2G adds in-process direct-source crawlers (Hiredly, Ricebowl/MauKerja) and one `BackgroundService` scheduler inside the API host (off by default, single instance, database-based overlap guard; no external scheduler, queue or cache). No HTTP endpoint is added, so the OpenAPI contract is unchanged. See [Phase 2G direct sources and scheduler](phase-2g-direct-sources-and-scheduler.md).

## OpenAPI

In Development, the API serves OpenAPI JSON at `/openapi/v1.json` and Swagger UI at `/swagger`. The document describes only implemented platform endpoints. OpenAPI describes cookie authentication and the anti-forgery header convention without marking currently anonymous endpoints as authenticated. No exported JSON file is checked in: retrieve the live document from the running development API so it stays consistent with actual routes.
