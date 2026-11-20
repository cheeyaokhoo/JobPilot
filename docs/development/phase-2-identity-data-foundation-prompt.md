# JobPilot — Phase 2: Identity & Data Foundation

## Mission

Implement only the minimum secure identity and persistence foundation needed for an invited, multi-user JobPilot application. The key product boundary is shared Global data versus User-owned data. Personal data must remain isolated even when a caller guesses or substitutes another user's identifier.

This prompt is an implementation brief, not authorization to invent product policy. Follow the current [Product & Technical Proposal](../product/jobpilot-product-technical-proposal.md), [solution architecture](../architecture/solution-architecture.md), and [API contract guidelines](../api/api-contract-guidelines.md). The running API's OpenAPI document remains authoritative for implemented HTTP contracts.

## Strict scope

In scope:

- Inspect the solution, current implementation, configuration, docs, working tree/Git status, and available test infrastructure before editing.
- Define and document the Global/User data boundary and Phase 2 Identity/persistence design before implementation.
- ASP.NET Core Identity persistence using the existing `ApplicationUser`, `JobPilotDbContext`, SQLite development / PostgreSQL production configuration, and EF Core.
- Provider-aware initial migration(s) for the Identity/invitation schema, with documented commands and evidence of which providers were actually verified.
- Seed the `Admin` and `User` roles safely and idempotently. Do not silently create a default administrator or commit credentials.
- Implement the minimum invitation-code issuance/redemption and registration foundation, if repository architecture supports it, with authorization and validation.
- Implement login and logout endpoints using the existing HTTP-only cookie and anti-forgery conventions.
- Update OpenAPI and documentation for implemented routes only.
- Add focused tests for authentication, role restrictions, one-time invitation redemption, and cross-user isolation/persistence rules that are part of the new implementation.

Out of scope: job scraping/crawling, source integrations, global job catalogue, matching/scoring, commute/routes/maps, daily digest/scheduling, company intelligence, email delivery, production deployment, payment, microservices, PWA, and broad frontend/product screens. Do not create placeholder endpoints or domain modules for these features. A minimal endpoint or UI required to exercise Phase 2 is acceptable only if justified and narrowly scoped.

## Required sequence — do not skip gates

### Step 1: Inspect and report

Before edits:

1. Inspect repository instructions (`AGENTS.md` and relevant local guidance), the solution/projects, Identity and EF registration, current routes/middleware/OpenAPI, configuration, tests, and all referenced documentation.
2. Record the actual Git status. Never discard, rewrite, or stage pre-existing user changes. Preserve the original console starter.
3. Identify what's already present versus missing. Phase 1 already registers Identity, `ApplicationUser`, roles, a `JobPilotDbContext`, provider selection, cookie defaults, and anti-forgery middleware; do not duplicate or replace them without a concrete reason.
4. Check available .NET SDK/packages/database tooling. Do not install tooling or modify machine-wide setup as part of this phase.

Provide a concise inspection summary and list any repository-specific conflicts before implementation. Continue without asking for approval for routine choices already fixed by the proposal. If the working tree is dirty, protect those changes and avoid touching the affected files.

### Step 2: Define the boundary and design

Before code changes, write a short Phase 2 design note under `docs/architecture/` or update the existing architecture document. It must describe:

- Which records are Global/shared and which are User-owned; this phase may implement Identity and invitation records only, not future job entities.
- How every user-owned record will be scoped to the authenticated `UserId`; explicitly forbid trusting a client-supplied owner ID.
- Proposed invitation lifecycle and which principal may issue invitations.
- Identity login/logout contract, cookie and anti-forgery behavior, role assignment, and safe first-Admin bootstrap approach.
- Migration strategy for SQLite and PostgreSQL and exactly what can be verified in the available environment.
- Data model, unique indexes/constraints, transaction boundaries, failure behavior, and tests.

Use these product constraints: Global data is shared product data; User data belongs to one authenticated user; Admin and User are the planned roles; invitation-based access is intended; SQLite is the development provider and PostgreSQL the production provider; browser auth uses an HTTP-only Identity cookie; all state-changing API requests use the existing anti-forgery token convention.

Invitation codes should be random, high-entropy, stored as a hash/verifier rather than reusable plaintext, single-use, and expiry-capable. Redemption must be atomic with account creation so concurrent requests cannot consume a code twice. Admin-only issuance and User role assignment are the defaults unless existing code or an explicit documented decision requires otherwise. Never log codes or passwords.

Do not choose insecure or irreversible policy by guesswork. If a missing decision materially changes security or data handling (especially initial Admin bootstrap, invitation expiry/registration fields, or migration deployment), document a safe recommendation and mark the decision pending. Ask the user only for decisions that block a safe implementation; meanwhile complete independent inspection/design work.

### Step 3: Implement incrementally

Implement the smallest coherent slice in this order, keeping each change buildable:

1. Identity schema/persistence and migration(s).
2. Safe, idempotent role provisioning and the approved Admin bootstrap mechanism.
3. Invitation issuance/redemption and registration with validation and atomic single-use semantics.
4. Login/logout endpoints and consistent `401`/`403`/validation responses.
5. OpenAPI and focused security/data isolation tests.

Use existing project boundaries. Keep HTTP concerns in API, use cases in Application, business invariants in Domain when justified, and EF/Identity persistence in Infrastructure. Avoid layering abstractions that do not serve this slice. Do not create future job entities or personal-data tables merely to demonstrate the boundary; document their required ownership rule instead.

For every state-changing endpoint, preserve CSRF enforcement and document the required token acquisition/header. Ensure cookies are HTTP-only and production-secure. Apply authentication and role authorization explicitly. The API must derive user identity from the authenticated principal. Use generic responses where needed to avoid disclosing whether a private resource or account exists.

### Step 4: Verify and report

Run only relevant checks; do not claim success unless observed. At minimum, where tooling is available:

- Restore/build the solution.
- Run focused tests, including registration/invitation single-use behavior, anonymous versus authenticated access, Admin-only issuance, role assignment, and attempted cross-user access.
- Apply migrations to a fresh SQLite database and verify Identity/invitation schema. Verify PostgreSQL migration behavior only if a local/approved PostgreSQL environment exists; otherwise state that it remains unverified and document the limitation.
- Start the Development API and inspect the live OpenAPI document for only implemented endpoints and accurate cookie/CSRF/error contracts.
- Check Git status and report only changes made for Phase 2; do not stage or commit.

If any verification cannot run due to missing tooling or unavailable database services, report it plainly. Do not quietly mark it complete.

## Acceptance criteria

- The Phase 2 design note states the Global/User boundary and Identity/invitation decisions and distinguishes confirmed policy from proposed implementation choices.
- Migrations create the intended Identity and invitation schema without destructive reset/drop operations.
- Admin and User role provisioning is idempotent and does not introduce default credentials.
- Invitation codes are protected at rest, expire according to the documented policy, and cannot be redeemed more than once even under concurrent attempts.
- Login/logout use ASP.NET Core Identity and the configured HTTP-only cookie; mutation endpoints honor anti-forgery validation.
- User role assignment cannot be escalated by client input. Admin-only operations reject ordinary users.
- No user-owned data access trusts a client-supplied owner ID; tests demonstrate isolation for any user-owned Phase 2 records introduced.
- OpenAPI describes implemented behavior only. No job, matching, commute, digest, crawler, or company-intelligence feature is added.
- Existing user changes and the original console starter remain intact; no destructive commands, staging, or commits are performed.
- Final report lists changed files, migration commands/providers tested, checks and their actual results, unresolved decisions, and Git status.

## Stop conditions

Stop before the affected implementation and report the blocker if the required database provider cannot be selected safely, the migration strategy would require destructive data loss, secure Admin bootstrap requires an unapproved deployment secret/configuration change, or the existing code contradicts the documented product boundary. Do not “fix” such a blocker by resetting databases, deleting migrations, weakening security, or widening the phase.
