# API contract guidelines

The ASP.NET Core API is the source of truth for HTTP request and response shapes. OpenAPI is served at `/openapi/v1.json` in Development; review contract changes with frontend consumers before implementation. Frontend types must be generated from or checked against this contract rather than independently defining server responses.

## Routes and methods

- Prefix resource routes with `/api/v1/`; use plural nouns for collections and stable identifiers for individual resources.
- Use `GET` to read, `POST` to create or perform a command, `PUT` to replace, `PATCH` to partially update, and `DELETE` to remove.
- A `GET` request must not change state. Group and tag endpoints by functional module.
- Do not add endpoints until the corresponding behavior is in scope and documented.

## JSON and fields

- Send and receive `application/json` using UTF-8. Use camelCase JSON property names.
- Use ISO 8601 date/time strings. Represent instants in UTC with `Z`; use a date-only value when no time or timezone is meaningful.
- Document nullable fields as nullable. Omit optional fields only when the contract says omission is valid; do not silently switch between omitted, `null`, and empty values.
- Keep error responses in RFC 7807 Problem Details format (`type`, `title`, `status`, `detail`, `instance`, plus documented extensions). Do not include stack traces, credentials, or personal data in production errors/logs.

## Status codes

- `200 OK`: successful read or update with a response body.
- `201 Created`: resource created; include a `Location` header.
- `202 Accepted`: asynchronous work accepted.
- `204 No Content`: successful operation with no response body.
- `400 Bad Request`: invalid input or anti-forgery validation failure.
- `401 Unauthorized`: authentication is missing or invalid.
- `403 Forbidden`: authenticated caller lacks permission.
- `404 Not Found`: resource does not exist or is outside the caller's visibility.
- `409 Conflict`: state or uniqueness conflict.
- `422 Unprocessable Content`: well-formed input fails business validation, when that distinction is useful.
- `429 Too Many Requests`: rate limit exceeded, when rate limiting is introduced.
- `500 Internal Server Error`: unexpected failure, returned as generic Problem Details.

## Pagination

Collection endpoints should use one documented convention consistently: `page` (1-based) and `pageSize` (bounded, default 25, maximum 100). Return `{ "items": [], "page": 1, "pageSize": 25, "totalCount": 0 }`. Prefer cursor pagination only when a use case needs stable traversal at larger data volumes, and version that contract explicitly.

## Authentication and authorization

Use ASP.NET Core Identity and the HTTP-only application cookie. Protected routes must document the cookie security scheme and required role/ownership policy. Do not put credentials in local storage or hand-roll password storage. Every state-changing API request must validate the anti-forgery token supplied in `X-XSRF-TOKEN`; obtain a request token from `GET /api/v1/security/csrf-token`. Enforce user ownership on personal data even when the user is authenticated.

Phase 2 identity routes currently implemented:

- `POST /api/v1/auth/register` accepts `email`, `password`, and `invitationCode`; successful registration consumes the invitation and assigns the `User` role. It requires `X-XSRF-TOKEN` and returns `201`.
- `POST /api/v1/auth/login` accepts `email` and `password`, sets the HTTP-only Identity cookie, and returns `204`; invalid credentials and unknown email return the same generic `401` Problem Details response. It requires `X-XSRF-TOKEN` and is limited to 20 attempts per peer IP per 300 seconds by default; excess attempts return `429`. See [Admin operations](../security/admin-operations.md) for Identity lockout and trusted proxy requirements.
- `POST /api/v1/auth/logout` requires the cookie and CSRF token; returns `204`.
- `GET /api/v1/auth/me` requires the cookie and returns the authenticated user's ID, email, and roles.
- `POST /api/v1/invitations` requires the Admin role and CSRF token. It returns the plaintext invitation code once, together with its expiry.
- `GET /api/v1/invitations` and `GET /api/v1/invitations/{id}` require the Admin role and return safe invitation metadata without codes or verifiers.
- `GET /api/v1/invitations/capacity` requires the Admin role and returns the configured user limit, active Users, active reservations, and remaining slots.
- `DELETE /api/v1/invitations/{id}` requires the Admin role and CSRF token. It returns `204` only for an unused, unexpired invitation and `404` otherwise.
- `GET /api/v1/search-profile` requires authentication and returns only the current user's complete Search Profile; an absent profile returns `404` with code `SEARCH_PROFILE_NOT_FOUND`.
- `PUT /api/v1/search-profile` requires authentication and `X-XSRF-TOKEN`. It creates the current user's profile (`201`) or fully replaces it (`200`), including all child collections. Validation failures return `400`. `409` (`SEARCH_PROFILE_CONFLICT`) is returned only when the save lost a race with another save for the same user; other persistence failures return a generic `500`.

See [Phase 2 Authentication and Invitation Contract](phase-2-authentication-frontend-contract.md) for request/response fields, cookie and CORS behavior, CSRF setup, validation failures, capacity responses, and authorization statuses.

Search Profile requests omit ownership identifiers. The server derives `UserId` from the authenticated principal. PUT fully replaces all editable scalar fields and child collections; an omitted or empty collection clears that category. Empty optional collections mean no restriction for future matching. Matching is covered by the [Personal Matching contract](phase-5-personal-matching-contract.md).

The Search Profile PUT body contains `isEnabled`, `jobPreferences` (`minimumSalary`, `maximumSalary`, `salaryCurrency`, `salaryPeriod`, `employmentTypes`, `workArrangements`), `keywords` (`keyword`, `type`), `locations` (`countryCode`, `state`, `city`), and `professionalBackground` (`highestEducation`, `fieldOfStudy`, `yearsOfExperience`, `skills`). `jobPreferences` and `professionalBackground` are required objects; collections may be omitted or empty to clear them. Defaults are enabled, `MYR`, and `Monthly`. Salary values cannot be negative, cannot exceed 9,999,999,999.99, have at most 2 decimal places, and minimum cannot exceed maximum; currency is a three-letter code; education and enum values must be supported. Keywords and skills are trimmed and case-insensitively unique; include/exclude keywords cannot overlap. Locations require a valid ISO alpha-2 country and state or city and are unique after trimming/case normalization. Experience is 0–60 years with at most 1 decimal place. Empty collections are no-restriction values for future matching. Response `createdAt` and `updatedAt` are UTC ISO 8601 values with a `Z` suffix. The order of returned collection entries is not guaranteed.

See [Phase 2E.2 Search Profile Frontend Integration](phase-2e-search-profile-frontend.md) for how the frontend consumes this contract, the UI-enforced MYR and Malaysia-only decisions, and known deferred backend gaps.

## Versioning and change control

The initial strategy is a major version in the URL (`/api/v1`). Compatible additive changes may remain within v1 when existing clients continue to work. Removing/renaming fields, changing meaning, tightening validation, or changing status/authorization behavior is breaking: document it, communicate it to frontend consumers, and introduce `/api/v2` when compatibility cannot be preserved. Update OpenAPI and shared frontend types in the same change. JSON remains the API representation.
