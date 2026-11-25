# Admin Bootstrap, Recovery, and Login Protection

## First Admin Bootstrap

Run this command on the server or an authorized host with access to the intended JobPilot database, after applying the SQLite or PostgreSQL migrations:

```powershell
dotnet run --project backend/JobPilot.API -- --bootstrap-admin --email admin@example.com
```

The command prompts for the Admin password and confirmation without echoing either value. Passwords must be at least 12 characters and must also pass the configured ASP.NET Core Identity validators. The password must not be supplied in command-line arguments or environment configuration.

Server access and database permissions are the Bootstrap trust boundary. There is no `Bootstrap:Secret` configuration requirement. Bootstrap creates roles if necessary, then checks for an existing Admin and creates the first account in a serializable transaction. A second or concurrent attempt cannot create a second Admin. Failures return a non-zero process exit code; success returns zero. The API does not expose an Admin-promotion endpoint.

## Admin Recovery

Run locally or through the authorized server console:

```powershell
dotnet run --project backend/JobPilot.API -- --recover-admin
```

The command prompts for the email, new password, and confirmation. It only resets an existing account that already has the Admin role; it never creates an account or promotes a User. The 12-character minimum and Identity password validators apply. Recovery uses ASP.NET Core Identity password-reset tokens and clears any existing Admin lockout in the same database transaction. Identity updates the security stamp. Existing cookies are rejected when the cookie security-stamp validator next checks them; the default validation interval is 30 minutes, so invalidation is not necessarily immediate. [Microsoft documents the validation interval and its default](https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.identity.securitystampvalidatoroptions?view=aspnetcore-10.0).

Recovery requires authorized host and database access. Do not pass a password as an argument, log it, or copy it into a shell history.

## Login protection

The `POST /api/v1/auth/login` endpoint uses the built-in ASP.NET Core fixed-window limiter, partitioned by the connected peer IP address. Defaults are 20 requests per 300 seconds; configure `LoginRateLimit:PermitLimit` and `LoginRateLimit:WindowSeconds` to adjust them. A rejected request returns `429`. Other endpoints do not use this policy.

The app currently does not enable forwarded headers. When running behind a reverse proxy, requests will be partitioned by the proxy's peer address unless trusted proxy configuration is explicitly added. Do not trust arbitrary `X-Forwarded-For` values. Configure only known proxy addresses before enabling forwarded-header processing; until then, ensure the deployment's network boundary makes the peer address useful for limiting.

Identity lockout remains enabled for non-Admin accounts: five failed attempts cause a five-minute lockout. Admin password failures do not increment the account lockout counter, preventing a caller who knows the Admin email from repeatedly locking out the only Admin; the per-IP limiter still applies. Admin Recovery can also clear a pre-existing Admin lockout.

Unknown email login attempts verify the supplied password against an ephemeral, randomly generated Identity-format dummy hash and return the same generic `401` response as an incorrect password. This reduces an obvious timing difference; it does not provide constant-time behavior.

## Deferred database and audit work

Invitation issuance and redemption use serializable transactions. PostgreSQL may abort a conflicting transaction with SQLSTATE `40001`; no retry is enabled because PostgreSQL runtime behavior has not been verified. Before production PostgreSQL deployment, verify the behavior and either add bounded retries that create a fresh transaction on every attempt or map the exhausted conflict to a documented retryable response. No external side effects occur inside those transactions.

Invitation revocation continues to record its revoked state and timestamp. `RevokedByUserId` is deferred because adding actor attribution requires schema and migration changes for both providers and is not required for this small security baseline.
