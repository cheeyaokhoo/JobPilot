# JobPilot development instructions

- Follow the confirmed stack: React, TypeScript, Vite, Tailwind CSS; C#, .NET 10, ASP.NET Core, EF Core, Identity, and cookie authentication; SQLite for development and PostgreSQL for production. Keep the frontend and backend separate in this modular monolith.
- Before implementing a feature, read the relevant materials in `docs/product/`, `docs/architecture/`, and `docs/api/` that exist and apply to that feature.
- Use API contract-first development. Update and follow the OpenAPI contract; frontend code must not invent API request or response shapes.
- Keep Global Data and User Data strictly separate. Enforce ownership and access on the backend.
- Never authorize using a `UserId` supplied by a frontend request. Derive the current user's identity from the authenticated backend principal.
- Do not add unapproved technologies, dependencies, services, or architectural complexity.
- Preserve existing code and user changes. Never run destructive Git commands without approval.
- After implementation, run relevant builds and tests. Report only checks that were actually run and their observed results.
- Update documentation when confirmed architectural or API decisions change.
- Work incrementally and implement only what the requested phase includes.

## Disposable database isolation

- Before integration, record the actual development database SHA-256, WAL state and integrity evidence. Repeat after testing. Stop immediately on unexpected changes or uncertain isolation.
- For file-backed tests, use a new disposable directory and explicit process environment variables Database__Provider=Sqlite, ConnectionStrings__Default and JOBPILOT_EXPECTED_DISPOSABLE_DB (absolute path). Never rely on command-line quoting. Disable unrelated paid providers, discovery and schedulers explicitly.
- Before startup resolve and inspect the effective absolute target, compare it with the intended disposable file, and abort for a mismatch, alias or actual development path. Confirm the connected main database again using PRAGMA database_list before exercising the API. A failed check ends the run.
- Use synthetic identities and isolated mock transports. Stop test servers and remove only resources created for the run. Preserve backups.

## Layered verification

- Establish the relevant baseline at the start of a formal package. Use targeted tests for isolated work and focused red-green regressions for defects.
- Close backend or frontend packages with the corresponding complete suite. For final phase acceptance run both suites at baseline and again at closeout. Verify migration and data integrity for database changes. Deployment also requires full regression and environment-specific checks.
- Reuse successful evidence within the same task while code and environment are unchanged. Avoid repeated full runs after small edits. Never weaken tests or add cases solely to inflate totals.
- Keep automated tests free of paid provider calls. Live checks need separate authorization. Report observed results only.
- Read relevant files, preserve existing design, make focused changes and summarize successful checks. Inspect detailed logs for failures and avoid repetitive reporting.
