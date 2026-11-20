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
