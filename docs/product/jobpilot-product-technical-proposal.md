# JobPilot Product & Technical Proposal

> **Status:** Living proposal. This document records confirmed decisions, separates recommendations from decisions, and lists unresolved questions. It records the planned product and the evidence available when decisions were made. See the [README](../../README.md#current-status) for current status and the [development history](../development/development-history.md) for the implemented phase sequence.

## 1. Product purpose

JobPilot is a small, multi-user job-intelligence platform intended to collect job opportunities, help each user assess and manage them, and deliver a useful daily summary. The product combines a shared catalogue of job listings with private user-specific preferences, matching, interactions, commute results, and digests.

The initial scale discussed is **2–10 users**, with an administrator inviting users. This is an initial target, not a measured capacity or a market-size claim. The service is intended to be cloud-hosted and usable through a responsive web interface. PWA support is a possible later enhancement.

## 2. Decision status

### Confirmed decisions

- The product is a small multi-user job-intelligence platform; the initial intended user group is 2–10 people.
- An administrator invites users. Access to shared job listings is common to users; personal data must be isolated per user.
- The frontend and backend are separate applications in one repository: React + TypeScript client and ASP.NET Core Web API.
- Backend baseline: C#, .NET 10, EF Core, and ASP.NET Core Identity. Browser authentication is planned around an HTTP-only Identity cookie, with anti-forgery protection for state-changing requests.
- First-Admin access is established only by a server-side Bootstrap command using an interactively confirmed password of at least 12 characters; authorized host and database access are the trust boundary. A separate server-side Recovery command can reset an existing Admin but cannot create or promote accounts. Neither operation has an HTTP endpoint.
- Login uses a configurable per-peer-IP limit (20 attempts per 300 seconds by default), generic failure responses, and dummy password verification for unknown email. Identity lockout remains enabled for Users; Admin password failures do not increment the Admin lockout counter.
- Invitation registration requires email, password, and code. Codes use at least 256 bits of randomness, store only a SHA-256 verifier, expire after seven days by default, and are single-use; Admins issue or revoke them, and registration assigns the User role server-side while consuming the invitation atomically with account creation.
- Phase 2E.1 Search Profiles are User-owned, one per authenticated user, and contain job preferences, keywords, locations, professional background, skills, employment types, and work arrangements. The API uses full replacement and derives ownership from the Identity principal.
- Database provider baseline: SQLite for development and PostgreSQL for production. EF Core is the ORM.
- API style: REST over JSON. OpenAPI is the interface contract and Swagger UI is used for interactive development documentation. Frontend and backend changes should agree on the contract.
- Keep the initial system a modular monolith. Do not introduce microservices, Kubernetes, Redis, or other infrastructure without a demonstrated need.
- The daily digest is scheduled for **08:00**. It must publish on schedule even if commute calculations are unfinished. A pending commute result is shown as **“Calculating”** while background work continues.
- Phase 1 established the solution structure, provider selection, Identity registration, cookie/anti-forgery support, health and CSRF endpoints, development OpenAPI/Swagger, and a minimal React shell. Phase 2 has added backend authentication/invitations and the private Search Profile API. Phase 2F adds the shared job schema and internal discovery foundation. Later work added a SerpApi Google Jobs channel and Phase 2G direct crawlers with a scheduler (all off by default). At that checkpoint there was no discovery HTTP API, matching, commute, digest, or company research feature.

### Proposed design (not frozen)

- Treat the database as one deployment initially, with explicit logical ownership boundaries: **Global** records are shared and **User** records belong to exactly one authenticated user. This is a proposal to keep the first release simple, not a decision to use one physical database forever.
- Derive the acting `UserId` from the authenticated server-side principal. Never accept a client-supplied owner ID as authority. Apply ownership filters in application use cases and verify them with cross-user tests.
- Keep job-source collection, matching, commute calculations, digest generation, and company research in background services or hosted workers when those phases are reached. Do not make the React client call external providers directly or expose provider credentials there.
- Apply provider-aware EF Core migrations through the controlled deployment process and verify SQLite and PostgreSQL compatibility rather than assuming migrations generated for one provider work unchanged on the other. PostgreSQL migration application and serializable concurrency behavior remain deployment-readiness items.
- Use the proposal for product intent, the solution architecture for technical boundaries, and the runtime OpenAPI document for the implemented API contract. Keep each document aligned as decisions change.

### Pending decisions

- Which sources may be enabled in production (Phase 2G crawlers exist for Hiredly, Ricebowl and MauKerja; the user accepted the robots.txt risk), the approved collection methods and permissions/terms, broader geographic coverage, and refresh cadence. Current source review is recorded in the Phase 2F architecture document.
- The controlled deployment sequence, rollback procedure, and PostgreSQL verification timing for the existing separate SQLite and PostgreSQL migration sets.
- Trusted reverse-proxy addresses and production deployment topology.
- Whether additional self-editable profile fields should be introduced beyond the confirmed Search Profile contract.
- Exact discovery/collection automation schedule, timezone, retry/backoff, source quotas, and operational alerting.
- Digest contents, inclusion window, weekend/holiday behavior, delivery channel, personalization, and handling of jobs already seen or dismissed.
- Commute origin model (home address, saved locations, or another choice), transport modes, provider, privacy/retention policy, and refresh triggers. The product rule for unfinished calculations is confirmed; the calculation design is not.
- Company-intelligence sources, fields, refresh cadence, attribution, and whether research is on demand or scheduled.
- Matching inputs, scoring method, explanation format, and whether users can tune weights.
- Cloud host, domain, deployment topology, backups, monitoring, email provider, and production secret management.
- Whether and when to add PWA support or native clients.

## 3. Product capabilities and boundaries

### Shared job catalogue

The global catalogue schema now holds normalized job postings and source/provenance metadata so users can eventually browse the same opportunities. Phase 2F implements normalization and an internal ingestion foundation. Since Phase 2G the catalogue is filled by direct crawlers (Hiredly, Ricebowl/MauKerja) and the SerpApi Google Jobs channel; every source is seeded disabled and enabled by an operator. There is no browse API or UI yet. A shared listing must not expose another user's private actions or preferences. See [Phase 2F Global Job Domain and Discovery](../architecture/phase-2f-global-job-discovery.md).

### Personal job workspace

Planned user-owned data may include saved preferences, match results, saved/favorited jobs, application/interview status, notes, commute outputs, and digest state. Exact entities and retention rules remain to be confirmed. Every record must be scoped to its owner in the API and persistence layer.

### Discovery and daily digest

Automated discovery/collection is planned, but its cadence and source policies remain open. The 08:00 digest publication rule is confirmed. The digest should use the latest available eligible information at its cutoff. Commute status is included without delaying publication: completed values are shown when available, unfinished work is shown as “Calculating,” and background calculation continues. Other digest rules remain pending.

### Commute intelligence

Commute estimates are a planned enrichment for jobs, not a Phase 2 feature. Calculations should run asynchronously and must not block digest publication. Provider selection, route modes, origin handling, caching, privacy, and failure states need product decisions before implementation.

### Company intelligence

Company profiles/research are planned future enrichment. The project has not selected sources, data fields, refresh rules, or implementation approach. This capability is expressly outside Phase 2.

## 4. Technical baseline

| Area | Current baseline / decision | Status |
|---|---|---|
| Frontend | React, TypeScript, Vite, Tailwind CSS, React Router | Confirmed; shell exists |
| Backend | C#, .NET 10, ASP.NET Core Web API | Confirmed; foundation exists |
| Architecture | Separate frontend and API in a single-repository modular monolith | Confirmed; foundation exists |
| API contract | REST/JSON; runtime OpenAPI; Swagger UI in Development | Identity, invitation, and Search Profile APIs implemented; no Global Job API yet |
| Persistence | EF Core; SQLite development, PostgreSQL production | Global Job and Search Profile schemas have provider-specific migrations; PostgreSQL runtime remains unverified |
| Identity | ASP.NET Core Identity, roles, HTTP-only cookie, anti-forgery token | Backend authentication, invitations, and Admin bootstrap/recovery implemented; see security documentation for verification limits |
| Background work | .NET hosted/background services | One `BackgroundService` discovery scheduler (Phase 2G), off by default; no other background jobs |
| External services | Job sources, maps/routes, email, AI provider(s) | Job sources: direct crawlers and SerpApi connected; DeepSeek Fetch connected but disabled; maps, email and AI matching not selected |
| Hosting | Cloud deployment | Intended; provider and topology pending |

The API is the authority for HTTP shapes. OpenAPI must document implemented routes, authentication requirements, anti-forgery requirements, status codes, nullability, and errors. Do not add speculative endpoints to the contract before behavior is in scope.

## 5. Global and user data boundary

### Global (shared) data

Candidate global data includes normalized job postings, employers/companies, source definitions, collection provenance, and public company intelligence. These records are visible to authorized users as shared catalogue data. “Global” means shared product data, not necessarily publicly accessible without authentication.

### User-owned data

Candidate user data includes account/profile data, preferences, saved jobs, match explanations, application interactions, personal notes, commute origins/results, and digest settings/history. These records must be available only to their owner and explicitly authorized administrators where an approved support workflow exists.

### Boundary rules

- The API obtains the owner from the authenticated Identity principal, never from a request body/query value.
- Reads, updates, deletes, exports, and background jobs enforce the same ownership boundary.
- Return a consistent not-found/forbidden policy that does not reveal another user's record existence unnecessarily.
- Global records do not embed one user's mutable state. User-specific state is represented separately and linked to a global record.
- Tests must prove that User A cannot read or mutate User B's records, including by substituting identifiers.
- Retention, deletion/export, administrator access, and audit requirements need confirmation before storing sensitive personal information.

## 6. Automation and daily operating rules

| Automation | Intended behavior | Status |
|---|---|---|
| Job discovery/collection | Periodically find and normalize opportunities from approved sources | Planned; schedule and source rules pending |
| Matching | Evaluate new/changed jobs against each user's preferences | Planned; matching approach pending |
| Commute calculation | Enqueue or refresh estimates independently of digest publication | Planned; provider and cadence pending |
| Daily digest | Publish at 08:00; do not wait for commute work; show “Calculating” for pending commute values and let background calculation continue | Confirmed rule; delivery/content details pending |
| Company intelligence | Gather/refresh company context | Planned; scope and cadence pending |

The timezone for the 08:00 schedule should be made explicit in configuration and product behavior before automation implementation. Asia/Kuala_Lumpur is the likely initial operating timezone based on the project context, but the referenced discussion did not explicitly freeze it; confirm before coding. Retries, idempotency, missed-run recovery, and per-user/source failure isolation should be designed with each worker.

## 7. AI-assisted collaboration

The discussed workflow assigns clear ownership and uses the API contract to let contributors work independently:

- A human product/architecture owner confirms scope and approves phase acceptance.
- GPT-6 Luna was recommended for primary architecture and implementation work; use High reasoning for Identity, data boundaries, API contracts, and complex debugging.
- GPT-5.6 Terra was recommended as an independent architecture/security review model, generally at High reasoning for phase reviews.
- Other AI contributors may work on frontend or data research only against explicit tasks and the agreed OpenAPI contract. DeepSeek was discussed as a possible job-data collection contributor, not as a selected production dependency.
- Avoid simultaneous edits to the same files. One contributor implements; another reviews. A human accepts the resulting change.
- Store durable product decisions in this proposal, technical boundaries in architecture docs, and request/response contracts in OpenAPI. Each phase prompt should specify scope, constraints, and acceptance evidence rather than asking an AI to build the whole product at once.

Model assignment is a workflow recommendation, not a runtime product dependency or a frozen requirement.

## 8. Development phases

This table preserves the proposed sequence and its early status snapshot. The implemented phases, including the different numbering for Phase 4 and Phase 9, are recorded in the [development history](../development/development-history.md).

| Phase | Scope | Status |
|---|---|---|
| 1. Project Foundation | Solution structure, React shell, API/OpenAPI, provider and security preparation, documentation | Completed per Phase 1 checklist; frontend build remains unverified because npm was unavailable |
| 2. Identity & Data Foundation | Identity persistence/migrations, data boundary, roles, login/logout, invitation registration, security/isolation tests | Backend foundation implemented; Phase 2 overall remains incomplete |
| 2F. Global Job Domain & Discovery Backend | Shared job/source/run schema, provider migrations, normalization, deduplication, internal discovery orchestration | Implemented; PostgreSQL runtime unverified. Source adapters were placeholders at 2F; Phase 2G added operational crawlers (see [Project status](../PROJECT_STATUS.md)) |
| 3. Global Job Database API | Shared job browsing and API | Planned |
| 4. Job Collection Pipeline | Approved sources, operational ingestion, scheduling, and refresh policy | Partly delivered by the SerpApi phase and Phase 2G (crawlers and scheduler, off by default); expiry/refresh policy still open |
| 5. Personal Matching | User preferences and per-user matching | Planned |
| 6. Commute Intelligence | Async routes and commute display | Planned |
| 7. Company Intelligence | Company research/enrichment | Planned |
| 8. Daily Digest & Automation | Scheduled discovery and 08:00 digest behavior | Planned; publication rule already decided |
| 9. React Frontend Integration | User-facing workflows against implemented OpenAPI contracts | Planned |
| 10. Cloud Deployment & Testing | Production hosting, operational controls, broader validation | Planned |

At this planning checkpoint, Phases 3–10 remained open. Phase 2F covered the shared job backend foundation. Source approvals and user-facing features were tracked separately.

## 9. Phase 2 scope summary

Phase 2 is **Identity & Data Foundation**, not a general business-feature phase. It should first inspect the existing implementation and establish the Global/User data boundary and Identity design. It then adds only the necessary persistence/migration, role, authentication, and invitation-registration foundation, with tests for access isolation and security behavior. It must preserve the existing console starter and avoid unrelated refactors or broad UI work.

The separate [Phase 2 development prompt](../development/phase-2-identity-data-foundation-prompt.md) is the execution brief. If that prompt and this proposal diverge, stop and resolve the product/architecture decision before broadening implementation.

## 10. Implementation evidence at the Phase 2 checkpoint

Phase 2F adds `Jobs`, `JobSources`, `JobSourceListings`, and `DiscoveryRuns`, plus provider-specific migrations and snapshots. The SQLite migration/schema behavior and discovery repository rules are covered by the backend test suite. Both provider snapshots report no pending model changes; PostgreSQL migration application/runtime is not verified. At Phase 2F the source adapters were disabled placeholders and no scheduled worker existed; Phase 2G later added operational adapters and a scheduler (off by default). No discovery HTTP route exists. The earlier Identity, invitation, and Search Profile implementation status is recorded in the linked architecture and development documents.

## 11. Change control

When a decision changes, update this proposal and the relevant architecture/API documents in the same work item. Keep “confirmed,” “proposed,” and “pending” labels explicit. Update implementation status only after inspecting the code and recording verification evidence.
