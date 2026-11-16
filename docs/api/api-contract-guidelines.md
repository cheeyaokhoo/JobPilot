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

## Versioning and change control

The initial strategy is a major version in the URL (`/api/v1`). Compatible additive changes may remain within v1 when existing clients continue to work. Removing/renaming fields, changing meaning, tightening validation, or changing status/authorization behavior is breaking: document it, communicate it to frontend consumers, and introduce `/api/v2` when compatibility cannot be preserved. Update OpenAPI and shared frontend types in the same change. JSON remains the API representation.
