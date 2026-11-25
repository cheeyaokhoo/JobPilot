# Phase 2 Authentication and Invitation Contract

This document describes the implemented Phase 2 API contract. The Development OpenAPI document at `/openapi/v1.json` is authoritative for the running API.

## Browser setup

- Obtain a request token with `GET /api/v1/security/csrf-token`. The response is `{ "requestToken": "..." }`; the API also sets the `JobPilot.XSRF` cookie.
- Send the returned token in `X-XSRF-TOKEN` on every state-changing `/api` request, including registration, login, logout, invitation creation, and invitation revocation. Missing or invalid tokens return `400` Problem Details.
- The Identity cookie is named `JobPilot.Auth`, is `HttpOnly`, and uses `SameSite=Lax`. It is `Secure` in production and follows the request scheme in Development. Send browser requests with credentials enabled so the cookie is included.
- Development CORS allows `http://localhost:5173` by default. `Cors:AllowedOrigins` can explicitly set trusted origins. Wildcards are rejected. Credentialed CORS is enabled only when explicit origins are configured; production has no default cross-origin allowlist.
- The repository's Vite development server proxies `/api` to the API, so the default development UI can use same-origin relative API paths.

## Endpoints

### `GET /api/v1/security/csrf-token`

Anonymous. Returns `200` with `{ "requestToken": "string" }` and sets the anti-forgery cookie.

### `POST /api/v1/auth/register`

Anonymous, with a valid CSRF token. Request:

```json
{
  "email": "person@example.com",
  "password": "...",
  "invitationCode": "..."
}
```

`201` returns `{ "email": "person@example.com" }` and a `Location` header for `/api/v1/auth/me`. The server assigns the `User` role; additional role fields are ignored. Invalid fields, duplicate email, and invalid, expired, revoked, or redeemed invitation codes return `400` Problem Details/Validation Problem Details. Failed registrations do not consume the invitation. Unexpected persistence or role-assignment failures return generic `500` Problem Details and the transaction rolls back.

### `POST /api/v1/auth/login`

Anonymous, with a valid CSRF token. Request is `{ "email": "...", "password": "..." }`. Success returns `204` and sets the Identity cookie. Invalid credentials and unknown email return the same generic `401` Problem Details response. The endpoint is limited to 20 requests per peer IP address per 300 seconds by default; rejected requests return `429`. Non-Admin accounts retain Identity lockout (five failed attempts, five-minute duration); Admin password failures do not increment the account lockout counter.

### `POST /api/v1/auth/logout`

Requires the Identity cookie and a valid CSRF token. Success returns `204` and expires the cookie. Anonymous callers receive `401`.

### `GET /api/v1/auth/me`

Requires the Identity cookie. Returns `200` with `{ "id": "...", "email": "...", "roles": ["User"] }`; anonymous callers receive `401`. The identifier is derived from the authenticated principal.

### `POST /api/v1/invitations`

Requires the Identity cookie, Admin role, and a valid CSRF token. Request is `{}` or `{ "expiryDays": 1 }`; omitted expiry uses the configured seven-day default, and allowed expiry is 1–30 days. Success returns `201` with `{ "id": 1, "code": "...", "expiresAt": "..." }` and a `Location` header for `/api/v1/invitations/{id}`. The plaintext code appears only in this response; persistence stores its SHA-256 verifier. `InvitationCapacity:MaximumUsers` defaults to 10 and is constrained to 1–10; existing User accounts and unexpired outstanding invitations both reserve capacity. `400` indicates invalid expiry or CSRF, `401` anonymous, `403` non-Admin, and `409` capacity has been reached.

### `DELETE /api/v1/invitations/{id}`

Requires the Identity cookie, Admin role, and a valid CSRF token. Success returns `204`. Missing, expired, revoked, or redeemed invitations return `404`; anonymous and non-Admin callers receive `401` and `403` respectively.

## Data handling

Passwords are processed by ASP.NET Core Identity. Invitation codes and passwords must not be logged or persisted in plaintext. Global/shared product records and User-owned records remain separate; any future User-owned access must derive its owner from the authenticated backend principal rather than a client-supplied `UserId`.


### `GET /api/v1/invitations`

Requires the Identity cookie and Admin role. Supports `page` (1-based, default 1) and `pageSize` (default 25, maximum 100). Returns `{ items, page, pageSize, totalCount }`; items include ID, derived status, created/expiry/redeemed/revoked timestamps, issuing Admin ID, and redeemer ID/email when redeemed. Plaintext codes and code verifiers are never returned.

### `GET /api/v1/invitations/{id}`

Requires the Identity cookie and Admin role. Returns the same safe metadata for one invitation, or `404` when the ID does not exist. Status is derived in this precedence: redeemed, revoked, expired, unused.

### `GET /api/v1/invitations/capacity`

Requires the Identity cookie and Admin role. Returns `maxUsers`, `activeUsers`, `reservedInvitations`, and `remainingSlots`. A reservation is an unredeemed, unrevoked invitation whose expiry is in the future. `remainingSlots = maxUsers - activeUsers - reservedInvitations`.

`DELETE /api/v1/invitations/{id}` returns `204` only for an unused, unexpired invitation; redeemed, expired, revoked, and missing invitations return `404`. Registration and issuance both check capacity within serializable transactions. SQLite also serializes those operations with a process-local gate to avoid in-process writer contention; SQLite's database write lock remains the cross-process guard. On SQLite, candidate expiry timestamps are materialized and compared in .NET because the EF SQLite provider does not support DateTimeOffset ordering; the revoke mutation is a parameterized SQL update using provider-mapped UTC timestamps. PostgreSQL uses native timestamp comparison. Serializable isolation may abort one concurrent transaction; this preserves the limit, though PostgreSQL concurrency has not been runtime-verified here.

Server-side first-Admin Bootstrap and Admin Recovery commands are documented in [Admin operations](../security/admin-operations.md). They are local host operations and do not add HTTP routes.
