# Solution architecture

## Shape

JobPilot is a single-repository modular monolith. The React client calls a separately hosted ASP.NET Core JSON API; the API, application, domain, and infrastructure projects are deployed together as one backend application. No microservices, distributed cache, or orchestration layer is introduced.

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
- **JobPilot.Domain** owns business concepts and rules. It has no infrastructure dependencies; business entities are intentionally deferred.
- **JobPilot.Infrastructure** owns EF Core, Identity persistence, database provider selection, and external integrations. It implements application-facing persistence needs as those needs are defined.
- **frontend** owns the responsive client, shared TypeScript API types, and HTTP service helpers. API shapes come from the contract, not frontend assumptions.

The original `JobPilot/JobPilot.csproj` console starter is retained unchanged alongside the new backend projects so existing material is preserved. New backend work belongs in `backend/`.

## Database strategy

EF Core is the only ORM. `Database:Provider` selects `Sqlite` or `PostgreSQL`; `ConnectionStrings:Default` supplies the connection. Development defaults to SQLite in `backend/JobPilot.API/App_Data/jobpilot.db`. Deployment should set `Database__Provider=PostgreSQL` and `ConnectionStrings__Default` from a secret store or environment variable.

SQLite and PostgreSQL differ in type mapping, collation, identity generation, and supported schema operations. Review provider-specific migrations against both providers; do not assume one provider's generated migration is portable. Identity services and the `JobPilotDbContext` are registered, but no schema is created and no migrations are generated in Phase 1.

## Authentication and data isolation

ASP.NET Core Identity is registered with `ApplicationUser` and role support. The application cookie is HTTP-only, uses `SameSite=Lax`, and requires HTTPS outside Development. Admin and User roles are provisioned through ASP.NET Core Identity. Authentication uses the HTTP-only application cookie; Admin invitation routes require the Admin role, and state-changing API routes use the anti-forgery header.

The API issues an anti-forgery request token at `GET /api/v1/security/csrf-token`. State-changing `/api` requests must include its value in `X-XSRF-TOKEN`; API requests that omit or fail validation receive a Problem Details 400 response. Ownership checks and per-user data isolation must be enforced in application use cases when personal data is introduced.

## OpenAPI

In Development, the API serves OpenAPI JSON at `/openapi/v1.json` and Swagger UI at `/swagger`. The document describes only implemented platform endpoints. OpenAPI describes cookie authentication and the anti-forgery header convention without marking currently anonymous endpoints as authenticated. No exported JSON file is checked in: retrieve the live document from the running development API so it stays consistent with actual routes.
