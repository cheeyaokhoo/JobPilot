# Phase 9 deployment architecture

Development retains Vite and the ASP.NET Core API as separate processes. Production uses one IIS application with the ASP.NET Core Module, framework-dependent .NET 10 and a separate PostgreSQL database. The frontend build is static. No Node server, background service host or container is needed. The browser uses relative /api/v1 URLs. No API contract changed.

## Request boundary

IIS must terminate valid public HTTPS and forward the correct scheme through trusted IIS integration. Do not enable blanket forwarded headers or accept arbitrary proxy addresses. Require HTTPS at the edge. The application redirects HTTP where possible and rejects requests still lacking HTTPS. Explicit hosts, HSTS, nosniff, secure HttpOnly Lax authentication and Strict antiforgery cookies, X-XSRF-TOKEN and server-derived owners apply. Production has no cross-origin frontend policy, Swagger UI or OpenAPI endpoint. Only known React paths can serve the SPA fallback. Add new UI routes to ProductionHosting.MapClient when extending the router. React guards retain signed-out deep links and default to Daily Digest. Keep application destinations subject to existing link governance.

## Persistence and trust

Global jobs, sources and companies are distinct from Identity, tracking, profiles, matching, commute settings and Digest ownership. No startup migration. API startup checks/provisions roles and may recover interrupted work, so use a migrated database and one instance. Matching and commute settings, AI permissions and scheduling are independent switches. No external provider credentials are required for offline acceptance.

Data Protection uses a stable JobPilot.Production discriminator across publish directories, a private durable filesystem key ring and RSA certificate wrapping. Identity and antiforgery cookies and owner-specific JobPilot.Commute.Origin.v1 data depend on it. Losing keys can require both reauthentication and re-entry of protected settings. No existing database key-ring store was found. Adding one would need schema, permissions and encryption review. Do not move the ring into wwwroot or a replaceable deployment. Keep keys separate per environment. See the [operator guide](../deployment/monsterasp-deployment-guide.md).

## PostgreSQL transactions

One process serializes invitation issuance and redemption through the same gate before starting serializable transactions. This avoids competing snapshots observed with SQLSTATE 40001. It does not coordinate independent processes. Search and personal state use transaction-scoped reads or row locks. Report and latest research run use one short consistent snapshot. Budget reservations are durable. External provider work must remain outside long transactions. Digest publication stays atomic. Avoid holding an open transaction over remote work. Do not blindly retry billable calls or a partially completed workflow.

The application audit found no session advisory locks, explicit transaction advisory locks, session SET, temporary tables, LISTEN/NOTIFY, SQL PREPARE or explicit driver preparation in the business paths. Personal changes use FOR UPDATE within a transaction. Automatic preparation must remain zero. Start the hosted trial with client pooling disabled to avoid compounding limits or relying on session reset. Review pool capacity and reset behavior before enabling it. EF reported exclusive migration locking. Run migrations once under a maintenance window using a provider-approved endpoint. Direct PostgreSQL verification cannot prove proxy DDL, lock timeouts, TLS or session reset behavior.

## Historical data decision

**A. Clean start (owner-approved for the first deployment).** Apply PostgreSQL schema and seeds, verify roles, sources and empty business tables. No collection until separately authorized. Allow roughly half a day for setup and checks after host clearance. This avoids copying stale evidence and private data. A clean database has no historical Explorer results.

**B. Approved global import.** Estimate two to four engineering days plus owner review and a rehearsal. Build a separate explicit, repeatable importer after approval. Freeze writers and fingerprint a consistent SQLite backup. Reconcile seeded JobSources by stable code and ID, then permitted discovery runs, Jobs, JobSourceListings, Companies and JobCompanies in FK order. Keep original GUIDs, references, source IDs, shared cross-source identities, canonical keys, observation and expiry evidence, raw salary and application destination JSON. Check for conflicts before merging. Convert UTC ticks to instants, account for PostgreSQL microsecond precision and numeric scale, and validate JSON without re-ranking. Exclude any restricted provider content unless retention and transfer are cleared. Exclude migration history, accounts, invitations, profiles, personal state, notes, budgets, Digests, credentials and keys. Stage and validate inside a controlled transaction. Reconcile counts, normalized fingerprints, duplicate identities, associations and FK checks before commit. Abort on drift. Preserve a separate target backup for approved recovery. No import implemented or performed.

The [readiness report](../development/phase-9b-production-readiness.md) separates local evidence from cloud gates.
