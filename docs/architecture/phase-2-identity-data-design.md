# Phase 2 Identity and data design

## Status

This note records the approved Phase 2 decisions and the implementation plan. Product-level rules below are confirmed by the Phase 2 implementation brief; concrete choices are proposals where noted.

## Confirmed boundary

- Global data is shared product data. User data belongs to one authenticated user. Phase 2 adds Identity account records and invitation records only; it does not add future job or personal-workspace entities.
- Any future user-owned record must be queried and mutated within the authenticated user's scope. The owner ID comes from the server-side authenticated principal, never a body, query, route, or header supplied by the client. No personal data access endpoint is in Phase 2, so isolation tests should cover the identity/invitation persistence rules rather than inventing a user-data table.
- Admin and User are the planned roles. Invitation issuance is Admin-only by default; successful invitation registration assigns User on the server. Client role fields are ignored/rejected.

## Invitation lifecycle

An Admin issues an invitation with an expiration time. Generate at least 256 random bits, show the plaintext code once, and store only a cryptographic verifier (for example, SHA-256 of the high-entropy code). Store creation, expiry, redemption time, and the issuing Admin ID. Redemption validates the code and expiry, creates a User-role account, and marks the invitation redeemed in one database transaction. Enforce a unique verifier and a conditional single-use update/row lock suitable for each provider; concurrent redemption must yield at most one account. Never log codes, passwords, or full registration payloads. Failed/expired/already-used codes receive a generic validation response.

Registration requires exactly email, password, and invitation code. The default invitation expiry is seven days. The implementation will use email as the normalized account identifier and will not persist additional profile fields. Any configurable expiry will have an explicit safe maximum.

## Identity and bootstrap

Use the existing `ApplicationUser`, `JobPilotDbContext`, Identity services, cookie, and `X-XSRF-TOKEN` middleware. Proposed routes: `POST /api/v1/auth/login`, `POST /api/v1/auth/logout`, `POST /api/v1/invitations` (Admin), and `POST /api/v1/auth/register` (invitation redemption). Login establishes the Identity application cookie; logout signs out. Both mutation routes require the existing anti-forgery token. Login failures should be generic. Registration assigns User role server-side.

Create the first Admin only through a one-time server-side command. Server and database access permissions are the trust boundary; there is no Bootstrap secret setting. The command requires an email and interactively confirmed password of at least 12 characters, refuses if an Admin exists, uses a serializable transaction, returns a non-zero exit code on failure, and exposes no public promotion endpoint. Admin Recovery is a separate local command that can reset only an existing Admin account.

## Persistence and migrations

Proposed schema: standard ASP.NET Core Identity tables plus an `Invitations` table with an integer/generated key, unique verifier, issuer foreign key to the Identity user, created/expiry/redeemed UTC timestamps, and a concurrency token or conditional redemption update. Keep invitation issuance/redeeming in Infrastructure-backed use cases, not HTTP handlers. One transaction encloses invitation consumption and Identity account/role assignment; rollback account creation if code consumption fails.

Maintain separate SQLite and PostgreSQL migration sets for this shared context, selected explicitly by provider. The infrastructure project's `JobPilotDesignTimeFactory` accepts `--provider Sqlite` or `--provider PostgreSQL` and sets the matching provider and migrations assembly; this avoids using the API's runtime SQLite default during PostgreSQL generation. Apply migrations explicitly as a controlled release step; API startup does not call `Migrate`.

Recovery verification on 2026-11-17 used EF CLI 10.0.15 from the ignored `backend/.tools/` folder, matching EF runtime/design/provider packages at 10.0.15 (Npgsql EF provider 10.0.3). Both migration sets generate scripts and report no pending model changes. SQLite migration was applied to a disposable temp database and the Identity, Invitation, and `__EFMigrationsHistory` tables were inspected by automated test. No PostgreSQL command-line client or local listener on port 5432 was found, so PostgreSQL application remains unverified.

### Invitation timestamp storage (DB-001, 2026-11-19)

The EF Core SQLite provider cannot translate `DateTimeOffset` ordering or range comparisons, which made `GET /api/v1/invitations` return HTTP 500. Invitation timestamps (`CreatedAt`, `ExpiresAt`, `RedeemedAt`, `RevokedAt`) therefore stay `DateTimeOffset` in the model but use a SQLite-only value converter in `JobPilotDbContext` (applied when `Database.IsSqlite()`): SQLite stores UTC ticks as `INTEGER`, PostgreSQL keeps native `timestamp with time zone` with no converter. Values read from SQLite come back with offset `+00:00`; the instant and 100 ns precision are preserved. The converter is scoped to `Invitation`; Identity's `LockoutEnd` is unchanged because Identity compares it in memory.

- Invitation timestamp predicates must be written as LINQ (including `ExecuteUpdateAsync`), not raw SQL, so the provider conversion is applied. The revoke endpoint was changed from raw SQL to `ExecuteUpdateAsync` for this reason.
- SQLite migration `ConvertInvitationTimestampsToUtcTicks` converts existing EF TEXT values (`yyyy-MM-dd HH:mm:ss.FFFFFFFzzz`, any offset) to UTC ticks and its `Down` restores EF TEXT format in UTC. The SQLite migrations generator emits table rebuilds at the end of a migration, so conversion SQL runs before the rebuild; a guard aborts the migration if any value cannot be converted. PostgreSQL needs no migration (`has-pending-model-changes` reports none).
- Before applying it to an existing SQLite database: stop the API, back up the `.db` file together with any `-wal`/`-shm` files, then run `dotnet ef database update` for the SQLite provider. Roll back with `dotnet ef database update InitialIdentityAndInvitations` or by restoring the backup.
- Verified by SQLite tests only (model mapping, round-trip, ordering/range/equality translation, endpoint ordering and pagination, migration up/down data preservation, migration guard). The PostgreSQL mapping is verified at model level only; PostgreSQL runtime remains unverified.

## Contracts and tests

Add only routes actually implemented and verify them in live OpenAPI. Use JSON and Problem Details consistent with `docs/api/api-contract-guidelines.md`; document 400 validation/CSRF, 401 anonymous, and 403 non-Admin behavior. Tests should cover role provisioning idempotency, anonymous/authenticated login/logout behavior, Admin-only issuance, role assignment independent of client input, invalid/expired/redeemed invitations, simultaneous redemption, cookie/CSRF behavior, and transaction rollback. Since Phase 2 adds no user-owned business records, document the principal-scoping rule and do not fabricate a personal-data endpoint solely for testing.

## Inspection boundary


The recovery adds provider-isolation tests, SQLite migration/schema tests, and an API startup test that verifies an unmigrated database remains without application tables. Phase 2B adds login/logout/me and invitation routes. Phase 2B.1 adds SQLite-backed authentication/invitation coverage. Phase 2D.3 adds testable Admin Bootstrap and Recovery services, the first-Admin and recovery commands, a 12-character Admin password minimum, Admin lockout recovery and no-failure-counter policy, built-in per-IP login limiting, and dummy password verification for unknown email addresses. The Admin Recovery service changes the Identity security stamp; cookie invalidation occurs on the next stamp validation (default interval 30 minutes). PostgreSQL issuance and redemption remain serializable without retries; SQLSTATE `40001` handling is still a production deployment-readiness task because PostgreSQL runtime is unavailable. The SQLite UTC-ticks migration and existing invitation schema are unchanged in this phase. Bootstrap and recovery logic are covered by SQLite-backed tests; the interactive success path has not been exercised end to end, and PostgreSQL concurrency remains unverified. Frontend Phase 2D.3 work is outside this backend task. Overall Phase 2 remains **INCOMPLETE** pending frontend hardening and deployment checks. The original console starter remains unchanged.
