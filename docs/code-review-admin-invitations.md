# Code Review — Admin Dashboard, Invitations, and First-Admin Bootstrap

Reviewed: 2026-11-20 · Scope: working tree on `master` (uncommitted Phase 2 changes) · Mode: read-only

> Historical review snapshot: its findings and example commands below describe the repository state on 2026-11-20 and are not current instructions. Phase 2D.3 addressed the Bootstrap secret/confirmation/recovery findings, login rate limiting, Admin lockout behavior, and unknown-email timing path. PostgreSQL SQLSTATE `40001` runtime handling remains deferred pending PostgreSQL verification. Use [current Admin operations instructions](security/admin-operations.md) for Bootstrap and Recovery.

Checks actually run during this review:

- `npx vitest run` (frontend): **5 files, 77 tests passed**
- `dotnet test backend/JobPilot.Tests`: **25 passed, 0 failed, 0 skipped**

No source files were modified.

---

## 1. Summary

The invitation feature is solid. It uses 256-bit codes, stores only a SHA-256 verifier, makes revoke and redeem atomic conditional updates, enforces Admin on the server, and has good 401/403 tests. The frontend correctly treats `RequireAdmin` as a UI-only check. The weakest area is the **first-Admin bootstrap**, which is untested and differs from its own design document. Top risks:
1. **The bootstrap "secret" is never verified.** The code only checks that it exists, so the documented operator-secret control does nothing (F1).
2. **There is no rate limiting on `/auth/login`, and lockout is on.** Anyone who knows the single Admin's email can keep that Admin locked out. Login timing may also reveal which emails exist (F2).
3. **Bootstrap has no password confirmation, uses Identity's default 6-character policy, and has no recovery path.** A mistyped password leaves an Admin nobody can sign in as, and bootstrap then refuses to run again (F3).

---

## 2. Findings

| ID | Severity | File:Line | Issue | Suggested fix |
|----|----------|-----------|-------|---------------|
| F1 | High | `backend/JobPilot.API/Program.cs:99-104` | `Bootstrap:Secret` is only checked for presence and is never compared with anything | Make the secret mean something (operator types it, compared with a stored hash) or remove it and update the design doc |
| F2 | Medium | `backend/JobPilot.API/Program.cs:205-215` | No rate limiting on login or register; lockout lets anyone lock out the Admin; possible timing-based email enumeration | Add per-IP or per-account rate limiting; hash a dummy password when the user is not found |
| F3 | Medium | `backend/JobPilot.API/Program.cs:106-107, 126-131` | Bootstrap has no confirm-password step, uses the default Identity policy (min 6 chars), hides why validation failed, and has no recovery path | Ask for the password twice, require a stronger Admin policy, show Identity error codes, document recovery |
| F4 | Medium | `frontend/src/admin/GenerateInvitationDialog.tsx:112` | One-time code dialog closes on backdrop click or Escape, so the code is lost but the invitation still holds a user slot | Pass `dismissible={false}` on the result modal, or confirm before closing if the code was not copied |
| F5 | Medium | `frontend/src/components/Modal.tsx:22-50` | No focus trap and the background is not inert; keyboard users can Tab behind the dialog and open a second one | Use native `<dialog>.showModal()` or add a Tab trap and set `inert` on the app root |
| F6 | Medium (Needs verification) | `backend/JobPilot.API/Program.cs:310-318, 356` | On PostgreSQL, serializable-transaction aborts (SQLSTATE 40001) become unhandled 500s with no retry | Catch serialization failures and retry, or return 409/503 Problem Details |
| F7 | Medium | `frontend/src/test/fetchMock.ts:37, 50-54` | `unexpected` calls are recorded but no test checks them; unknown routes quietly return 599 | Fail on unexpected routes (throw, or assert in `afterEach`) |
| F8 | Medium | `frontend/src/pages/AdminDashboardPage.test.tsx` (whole file); `backend/JobPilot.Tests` | Important paths are untested: bootstrap, revoke 500/network errors, 401 mid-session on the dashboard, Generate double-submit, backdrop dismissal, page clamping | Add the tests listed in §3 F8 |
| F9 | Medium | `backend/JobPilot.API/Program.cs:96-144, 299-406` | Bootstrap, issuance, and redemption logic sit in top-level `Program.cs`, against the design doc; bootstrap cannot be unit-tested | Move into Infrastructure services (`AdminBootstrapper`, `InvitationService`) |
| F10 | Low (Needs verification) | `backend/JobPilot.Infrastructure/DependencyInjection.cs:58-79`; `Program.cs:229-236` | Authorization uses role claims cached in the cookie (refreshed about every 30 min), but `/me` reads roles from the database; Admin session lasts 14 days, sliding; logout does not invalidate copied cookies | Shorten `ExpireTimeSpan` and `ValidationInterval`; call `UpdateSecurityStampAsync` on role change and logout |
| F11 | Low | `backend/JobPilot.API/Program.cs:113-124, 103, 137` | Bootstrap checks for an existing Admin outside the transaction (race); exits with code 0 on failure; `DeleteAsync` after rollback does nothing | Check inside a serializable transaction; set `Environment.ExitCode = 1`; remove the dead delete |
| F12 | Low | `backend/JobPilot.API/Program.cs:79, 199, 279` | One raw `SemaphoreSlim` singleton is injected under two names (`sqliteRedemptionGate`, `capacityGate`) | Wrap it in a named type such as `SqliteCapacityGate` |
| F13 | Low | `Program.cs:116, 133, 238, 334`; `RoleProvisioner.cs:9`; `frontend/src/auth/roles.ts:3` | Role names are repeated as string literals; the Admin policy is an inline lambda | Add `Roles.Admin` constants and a named `"AdminOnly"` policy |
| F14 | Low | `frontend/src/components/Modal.tsx:16-20`; `GenerateInvitationDialog.tsx:110-112` | After generating, focus is lost: the focused Submit button unmounts and the reused Modal never refocuses | Focus the code or Copy button when `created` is set |
| F15 | Low | `frontend/src/admin/GenerateInvitationDialog.tsx:84-91` | If the create response is lost after the server commits, the UI shows a generic error; a retry creates a second invitation and the first holds a slot | Tell the admin to check the list for an unexpected `unused` row and revoke it |
| F16 | Low | `frontend/src/pages/AdminDashboardPage.test.tsx:504-518` | The double-submit test passes because the button is disabled, not because of the `inFlight` ref; it relies on `setTimeout(0)` timing | Test the ref by calling `requestSubmit()` twice in one `act`, or drop the claim |
| F17 | Low | `frontend/src/components/AppHeader.tsx:52-59` | Sign-out re-implements the `Button` styles; every page mounts `AppHeader` itself | Reuse `<Button>`; consider an authenticated layout route |
| F18 | Low | `README.md` (no bootstrap section) | README does not explain how to create the first Admin | Document the command, the required config, and the recovery steps |

---

## 3. Detailed comments

### F1 — High — The bootstrap secret is never verified

`backend/JobPilot.API/Program.cs:96-104`

```csharp
if (args.Contains("--bootstrap-admin", StringComparer.Ordinal))
{
    var emailArg = args.SkipWhile(arg => arg != "--email").Skip(1).FirstOrDefault();
    var secret = app.Configuration["Bootstrap:Secret"];
    if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(emailArg))
    { ... return; }
```

`secret` is never used after this check (`grep Bootstrap` finds no other use). `WebApplication.CreateBuilder(args)` loads command-line configuration, so this works with any value:

```powershell
dotnet JobPilot.API.dll --bootstrap-admin --email me@x.test --Bootstrap:Secret=anything
```

**Why it matters:** `docs/architecture/phase-2-identity-data-design.md:23` says bootstrap must be a "one-time command requiring an operator-supplied secret". The code meets the letter of that but not its intent. Reviewers and operators may think there is a second factor when the only real barrier is shell access plus the DB connection string. Practical risk is limited: the code only runs on the host, refuses once an Admin exists, and there is no HTTP route. That is why this is High rather than Critical. It is still a security control that silently does nothing.

**Fix (pick one, then align the doc):**
- *Make it meaningful.* Store only a hash in config, have the operator type the secret, and compare in constant time. Refuse to start the web host while `Bootstrap:SecretHash` is still set, so it gets removed after use.
- *Remove it.* State in the design doc that host access is the trust boundary.

```csharp
var expectedHash = app.Configuration["Bootstrap:SecretHash"]; // hex SHA-256, never the plaintext
Console.Write("Bootstrap secret: ");
var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(ReadSecret()));
if (expectedHash is null || !CryptographicOperations.FixedTimeEquals(supplied, Convert.FromHexString(expectedHash)))
{
    Console.Error.WriteLine("Bootstrap refused.");
    Environment.ExitCode = 1;
    return;
}
```

### F2 — Medium — No rate limiting; Admin lockout; possible account enumeration

`backend/JobPilot.API/Program.cs:205-212`

```csharp
var user = await users.FindByEmailAsync(request.Email.Trim());
if (user is null) return Results.Problem(statusCode: 401, title: "Invalid email or password.");
var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
```

- `lockoutOnFailure: true` with Identity defaults means 5 failures lock the account for 5 minutes. With one Admin and no rate limiting, anyone who knows (or guesses) the Admin email can keep the Admin locked out by sending 5 bad logins every 5 minutes.
- An unknown email returns before any password hashing, while a known email runs PBKDF2. The response-time gap can reveal which emails are registered. *Needs verification:* the size of the gap was not measured.
- No rate limiter is configured anywhere (`grep RateLimit` finds nothing). `docs/product/jobpilot-product-technical-proposal.md:38` lists rate limits as a pending decision.

**Fix:** Add per-IP and per-email rate limiting on `/auth/login` and `/auth/register`. ASP.NET Core ships `Microsoft.AspNetCore.RateLimiting` in the shared framework, so no new package is needed, but per `AGENTS.md` this still needs approval. Behind a reverse proxy, `UseForwardedHeaders` is needed for a correct client IP. Hash a dummy password when the user is not found so both paths take similar time.

```csharp
if (user is null)
{
    users.PasswordHasher.VerifyHashedPassword(DummyUser, DummyHash, request.Password); // equalise timing
    return Results.Problem(statusCode: 401, title: "Invalid email or password.");
}
// ...
auth.MapPost("/login", ...).RequireRateLimiting("auth");
```

### F3 — Medium — Bootstrap password handling

`backend/JobPilot.API/Program.cs:106-107, 126-131`

```csharp
Console.Write("Admin password: ");
var password = ReadSecret();
...
if (!create.Succeeded)
{
    await transaction.RollbackAsync();
    Console.Error.WriteLine("Bootstrap failed: account validation was not satisfied.");
```

- **No confirmation prompt.** Input is not echoed (`ReadKey(intercept: true)`), so a typo goes unnoticed. The Admin is created with a password nobody knows, and the next bootstrap run fails with "an Admin already exists". There is no reset command, so recovery means editing the database by hand.
- **Weak minimum for the most privileged account.** No `PasswordOptions` are set (`DependencyInjection.cs:51-56`; `Program.cs:81` only sets `RequireUniqueEmail`), so Identity's default of 6 characters plus character classes applies.
- **Unhelpful error.** The operator can't tell whether the password or the email was rejected. This is a local CLI, so printing `create.Errors.Select(e => e.Code)` leaks nothing useful to an attacker.
- `Console.ReadKey` throws when stdin is not a TTY (for example `docker exec` without `-t`). *Needs verification* in the target hosting environment.

**Fix:** Ask for the password twice and compare; require at least 12 characters for bootstrap; print the Identity error codes; document an operator recovery command (for example `--reset-admin-password`, protected the same way as F1).

### F4 — Medium — The one-time invitation code can be lost by accident

`frontend/src/admin/GenerateInvitationDialog.tsx:110-112` and `frontend/src/components/Modal.tsx:11, 24, 33-35`

```tsx
if (created) {
  return (
    <Modal title="Invitation generated" onClose={close}>   // dismissible defaults to true
```

```tsx
onMouseDown={(event) => {
  if (event.target === event.currentTarget && dismissible) onClose()
}}
```

A stray click outside the dialog or a reflexive Escape throws the code away for good (by design, it can't be shown again). The invitation still holds one of at most 10 user slots for up to 30 days until an admin notices and revokes it. The page has no hint about which row the lost code belongs to, apart from `#id` in the dialog that just closed.

**Fix:** Make the result view closable only with **Done**. Optionally ask for confirmation if the code was never copied.

```tsx
<Modal title="Invitation generated" onClose={close} dismissible={false}>
```

### F5 — Medium — The modal has no focus trap and the background stays interactive

`frontend/src/components/Modal.tsx:22-50`

The dialog sets `aria-modal="true"`, but nothing stops Tab from leaving it. Keyboard users can reach the header links, **Sign out**, **Generate invitation**, and the table's **Revoke** buttons while a dialog is open. From inside the Generate dialog a keyboard user can open the Revoke dialog on top of it. Both dialogs listen for Escape on `document` (`:26`), so one Escape closes both, which can also discard a just-generated code (see F4).

**Fix:** Use the native `<dialog>` element with `showModal()`. It provides a top layer, an inert background, and Escape handling with no new dependency. Alternatively, add a Tab/Shift+Tab trap and set `inert` on `#root` while the modal is open.

### F6 — Medium (Needs verification) — PostgreSQL serialization failures become HTTP 500

`backend/JobPilot.API/Program.cs:310-318` (issue) and `:356-399` (register)

```csharp
await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, context.RequestAborted);
var summary = await GetInvitationCapacityAsync(db, capacity.MaximumUsers, now);
...
await db.SaveChangesAsync(context.RequestAborted);
await transaction.CommitAsync(context.RequestAborted);
```

On PostgreSQL (the production provider), two concurrent issue or redeem requests that conflict under serializable isolation make one transaction fail with SQLSTATE `40001`. Nothing catches it, so `UseExceptionHandler` returns a generic 500. Capacity stays correct, but the admin (or a registering user) sees "could not be generated" for a temporary, retryable condition. `docs/architecture/phase-2-identity-data-design.md` notes that PostgreSQL concurrency has not been verified at runtime. This is marked *Needs verification* because it was not exercised here.

**Fix:** Retry the unit of work a few times on `PostgresException { SqlState: "40001" }`. If retries run out, return `409` or `503` Problem Details.

### F7 — Medium — The test fetch mock hides unexpected calls

`frontend/src/test/fetchMock.ts:37, 50-54`

```ts
const route = routes[key]
if (!route) {
  unexpected.push(key)
  return new Response(null, { status: 599 })
}
```

No test checks `mock.unexpected`. A bug that calls the wrong URL (for example a changed query-string order in `listInvitations`), or makes an extra Admin call, gets a quiet 599 that the UI turns into a generic error. Many assertions would still pass. The "denies normal User accounts without calling Admin APIs" test filters `calls` by hand, which is the right idea, but most tests don't.

**Fix:** Throw for unknown routes, or add a global assertion:

```ts
// in mockFetch
if (!route) throw new Error(`Unexpected fetch: ${key}`)
// or in each suite
afterEach(() => expect(mock.unexpected).toEqual([]))
```

### F8 — Medium — Test coverage gaps

What `AdminDashboardPage.test.tsx` does **not** cover:

- **Revoke failure other than 404:** a 500 or network error should keep the dialog open, show the inline error, and re-enable the button (`RevokeInvitationDialog.tsx:38-40`). This is untested.
- **Session expiry while on the dashboard:** a 401 from capacity, list, create, or revoke should redirect to `/login` and drop any code being shown. `App.test.tsx` covers 401 on the Home page only.
- **Generate:** double-submit, network failure, and backdrop dismissal (F4) are untested. `dismissible={!submitting}` is tested for Revoke only.
- **Page clamping:** the `page > lastPage` branch in `AdminDashboardPage.tsx:47-51` is never reached.
- **Anti-forgery retry for POST/DELETE through the dashboard:** covered generically in `api.test.ts:51-76`, which is acceptable.
- **Keyboard and focus behaviour of `Modal`:** focus moves into the dialog, focus returns on close, and Tab stays inside (F5, F14).
- **A user with both `User` and `Admin` roles.**
- Low-value assertions: `:216-225` ("never displays codes") passes trivially because `InvitationTable` only renders allow-listed fields. It is fine as a regression guard but does not test any filtering logic. `:136` asserts exactly two permission messages, which ties the test to the current layout.

Backend: no test exercises `--bootstrap-admin` (refuse when an Admin exists, refuse without secret or email, rollback on role failure). The design doc confirms "Bootstrap process behavior … not exercised end to end." Lockout behaviour (F2) is also untested. Both need F9 to be testable.

### F9 — Medium — Business logic lives in top-level `Program.cs`

`backend/JobPilot.API/Program.cs:96-144` (bootstrap), `:299-339` (issuance and capacity), `:343-406` (registration)

`docs/architecture/phase-2-identity-data-design.md:27` says: *"Keep invitation issuance/redeeming in Infrastructure-backed use cases, not HTTP handlers."* Today all of it, including the bootstrap flow, is top-level statements and static local functions in a 439-line `Program.cs`. As a result:
- bootstrap cannot be unit- or integration-tested without spawning a process (F8);
- the capacity query is shared by two handlers through a static local function;
- the `JobPilot.Application` and `JobPilot.Domain` projects stay empty while the API project holds the domain rules.

**Fix:** Move the logic into `JobPilot.Infrastructure` services (`InvitationService.IssueAsync/RevokeAsync/RedeemAsync`, `AdminBootstrapper.RunAsync(email, password, secret)`). Keep the endpoints thin; the existing integration tests will cover the move.

### F10 — Low (Needs verification) — Session lifetime and role freshness

`backend/JobPilot.Infrastructure/DependencyInjection.cs:58-66`; `Program.cs:229-236`

```csharp
options.SlidingExpiration = true;   // ExpireTimeSpan not set → 14-day default
```

- The `RequireRole("Admin")` check reads the role claim cached in the cookie. Identity's `SecurityStampValidator` rebuilds that principal about every 30 minutes by default. `/auth/me` reads roles fresh from the database (`users.GetRolesAsync(user)`), so after a demotion the UI and the API can disagree for up to that interval. There is no user management yet, so this is latent.
- An Admin session slides for 14 days by default.
- `SignOutAsync` (`:222`) only clears the browser cookie. A copied cookie stays valid until it expires.

**Fix:** Set `ExpireTimeSpan` to a few hours, shorten `SecurityStampValidatorOptions.ValidationInterval`, and call `UpdateSecurityStampAsync` on logout and on any future role change. *Needs verification:* confirm the default intervals for the Identity version in use.

### F11 — Low — Bootstrap robustness

`backend/JobPilot.API/Program.cs:113-124, 133-139`

```csharp
var adminsExist = await (...).AnyAsync();          // outside the transaction
if (adminsExist) { ...; return; }
await using var transaction = await db.Database.BeginTransactionAsync();
...
await transaction.RollbackAsync();
await users.DeleteAsync(admin);                    // row no longer exists after rollback
```

- **Race:** check-then-create, with the check outside the transaction. Two runs at the same time can both create Admins. The risk is low because this is an operator CLI.
- **Exit code:** every failure path does `return;` without setting a code, so the process exits 0. A deployment script can't detect a failed bootstrap.
- **Dead code:** `DeleteAsync` after `RollbackAsync` targets a row that no longer exists. Identity's store catches the concurrency failure and returns `Failed`, which is then ignored, so the call does nothing.

**Fix:** Run the existence check inside a serializable transaction (or take an exclusive lock), set `Environment.ExitCode = 1` on failure, and delete the `DeleteAsync` line.

### F12 — Low — One unnamed semaphore under two names

`backend/JobPilot.API/Program.cs:79, 199, 279`

```csharp
builder.Services.AddSingleton(new SemaphoreSlim(1, 1));
... SemaphoreSlim sqliteRedemptionGate ...   // register
... SemaphoreSlim capacityGate ...           // issue
```

Both names resolve to the same instance. That is correct, because issue and redeem must serialize against each other. But the names suggest two separate gates, and any future `SemaphoreSlim` dependency would silently share this lock. Wrap it in a type, for example `public sealed class SqliteCapacityGate { public SemaphoreSlim Lock { get; } = new(1, 1); }`.

### F13 — Low — Role names and policy repeated as literals

`"Admin"` and `"User"` appear in `Program.cs:116, 133, 238, 334, 378`, `RoleProvisioner.cs:9`, and `frontend/src/auth/roles.ts:3`. The Admin rule is an inline `policy => policy.RequireRole("Admin")`. A named policy (`options.AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Admin))`) plus shared constants makes future endpoints easier to keep consistent and easier to search for.

### F14 — Low — Focus is lost after a successful generation

`frontend/src/components/Modal.tsx:16-20`; `frontend/src/admin/GenerateInvitationDialog.tsx:110-112, 153-154`

Both branches render `<Modal>` at the same tree position, so React reuses the same instance and the mount-only focus effect (`[]` deps) does not run again. The focused **Generate** button unmounts and focus falls to `<body>`. Screen-reader users get no announcement that the code is now shown. Focus the **Copy code** button (or the `<code>` element with `tabIndex={-1}`) when `created` becomes set, or key the modal (`<Modal key="result" …>`).

### F15 — Low — Lost create response leaves an invitation nobody can use

`frontend/src/admin/GenerateInvitationDialog.tsx:84-91`

If `POST /invitations` commits but the response never arrives (timeout or dropped connection, `ApiError` status 0), the dialog shows "Unable to reach JobPilot…". The natural retry creates a second invitation, and the first one holds a slot with a code nobody saw. Change the network-error message to tell the admin to refresh and revoke any unexpected `unused` invitation.

### F16 — Low — The duplicate-submit test doesn't test the guard it claims to

`frontend/src/pages/AdminDashboardPage.test.tsx:504-514`

```ts
fireEvent.click(confirm)
fireEvent.click(confirm)
...
await new Promise((resolve) => setTimeout(resolve, 0))
expect(mock.callsTo('DELETE', '/api/v1/invitations/4')).toHaveLength(1)
```

`fireEvent` is wrapped in `act`, so `setSubmitting(true)` is applied before the second click. React does not fire `onClick` on a disabled button. The test would still pass if the `inFlight` ref were removed. The `setTimeout(0)` wait also depends on timing. Either test the ref directly (two handler calls in one `act`) or describe the test as "disables the button".

### F17 — Low — `AppHeader` duplicates the shared `Button`

`frontend/src/components/AppHeader.tsx:52-59` restates the `secondary` button classes from `components/Button.tsx:7, 21` by hand. Use `<Button onClick={handleLogout} disabled={signingOut}>`. Also, `HomePage`, `AdminDashboardPage`, and `AccessDeniedPage` each mount `<AppHeader />`. A layout route under `RequireAuth` would remove that repetition and keep the header mounted across navigation.

### F18 — Low — README doesn't explain how to create the first Admin

`README.md` describes the Admin dashboard but not how an Admin account comes to exist. Add a short section covering the command, the config and secret it needs, that it refuses once an Admin exists, and the recovery procedure:

```powershell
dotnet run --project backend/JobPilot.API -- --bootstrap-admin --email admin@example.com
```

---

## 4. First-time Admin login flow review

**Path traced:** fresh database → migrations → bootstrap CLI → login → cookie → `/me` → `RequireAdmin` → Admin API.

| Step | Where | Behaviour | Assessment |
|------|-------|-----------|------------|
| 1. Schema | `docs/architecture/phase-2-identity-data-design.md` | Migrations are applied as a separate release step; startup does not call `Migrate`. | OK |
| 2. Roles | `Program.cs:110, 146-149`; `RoleProvisioner.cs` | `Admin` and `User` are created idempotently on bootstrap and at every web startup. There is a test for this (`RoleProvisioningIsIdempotent`). | OK |
| 3. Gate | `Program.cs:96-104` | Needs `--bootstrap-admin`, `--email`, and a **non-empty** `Bootstrap:Secret`. | **Secret is not verified (F1)** |
| 4. Credentials | `Program.cs:106-107, 408-420` | The operator types the password at an interactive prompt without echo. **No default credentials** exist anywhere, and the password never appears in argv or config. | Good. No confirmation, weak default policy (F3) |
| 5. Single-use | `Program.cs:113-122` | Refuses if any user has the Admin role. | Check is outside the transaction (F11) |
| 6. Create | `Program.cs:124-142` | Creates the user (`EmailConfirmed = true`) and assigns Admin in one transaction; commits. | OK. Exit code 0 on failure, dead `DeleteAsync` (F11) |
| 7. Forced password change | n/a | None. **Not needed** because there is no default or temporary password: the operator chooses it. | Acceptable by design |
| 8. Login | `Program.cs:205-215` | `FindByEmailAsync` → `CheckPasswordSignInAsync(lockoutOnFailure: true)` → `SignInAsync(isPersistent: false)`. Errors are generic. | Lockout DoS and timing (F2) |
| 9. Session | `DependencyInjection.cs:58-79` | HttpOnly `JobPilot.Auth` cookie, SameSite=Lax, Secure outside Development, 401/403 instead of redirects. Role claims sit inside the encrypted cookie ticket; nothing is stored in browser storage. | Good. 14-day sliding lifetime, stale role claims (F10) |
| 10. CSRF | `Program.cs:156-172`; `AuthContext.tsx:63-70` | Anti-forgery is required for login itself. The frontend drops its token after sign-in because the token is tied to the identity. | Good |
| 11. UI | `RouteGuards.tsx:43-47`; `AppHeader.tsx:41-45` | `RequireAdmin` reads `/me` roles and is commented as UI-only. | Good |
| 12. API | `Program.cs:238` | The whole `/api/v1/invitations` group requires the Admin role. There are 401/403 tests for create, revoke, list, get, and capacity (`IdentityApiTests.cs:131-147, 329-335`). | Good |

**Running it twice:** the second run prints "Bootstrap refused: an Admin already exists." and exits **with code 0** (F11). Two runs at the *same moment* can both pass the check (F11).

**Run by someone else:** there is no HTTP route to bootstrap or promote, so a remote attacker cannot reach it. Anyone who can run the API binary on the host with the production connection string can bootstrap **if no Admin exists yet**, because the secret is not checked (F1). That leaves a window between deployment and the first bootstrap, and again whenever the Admin role becomes empty (for example after a manual DB fix). The secret was meant to close those windows.

**Lost access:** if the Admin forgets the password or mistypes it during bootstrap (F3), there is no supported recovery path. Bootstrap refuses because an Admin exists, and there is no reset command or email flow. Recovery means editing the database by hand. This should be a documented decision (see Questions).

---

## 5. What was done well

- **Invitation codes:** 32 bytes from `RandomNumberGenerator` (256 bits), Base64Url-encoded. Only an unsalted SHA-256 verifier is stored, which is appropriate for high-entropy secrets, with a unique index (`Program.cs:314-315`; `JobPilotDbContext.cs:20-21`). The plaintext code is returned once and never logged (there is a test for this).
- **Single use and replay:** redemption and revocation are conditional `ExecuteUpdateAsync` calls whose predicates cover the state and, for revocation, expiry (`Program.cs:290-293, 391-397`), with concurrency tests (`ConcurrentRedemptionCreatesAtMostOneAccount`, etc.). Expiry is checked again right before consumption (`:385-390`).
- **Ownership comes from the principal:** `CreatedByUserId` is taken from `ClaimTypes.NameIdentifier` and never from the request (`Program.cs:303`). The `User` role is assigned on the server. This matches `AGENTS.md`.
- **Capacity:** a serializable transaction plus an in-process gate for SQLite, with concurrency tests for issue against redeem.
- **Auth plumbing:** 401/403 status codes instead of cookie redirects, anti-forgery middleware covering every state-changing `/api` call, a CORS allow-list that rejects wildcards, generic login and registration errors, and cookie flags covered by tests.
- **Frontend boundaries:** `RequireAdmin` and `roles.ts` say clearly that they only control the UI. `services/invitations.ts` goes entirely through the shared client (credentials, CSRF, 401 handling). Types mirror the documented contract. `resolveRedirectTarget` blocks open redirects and has tests.
- **One-time code handling:** kept only in component state, cleared when the dialog closes, and never passed to `onGenerated`. Tests check storage, console output, Escape, Done, and navigation.
- **Async correctness on the dashboard:** `active` flags drop stale responses, figures stay visible during a background refresh, both dialogs have `inFlight` guards, and a 404 on revoke is turned into a clear "no longer revocable" message.
- **Tests read like user flows:** they query by role and accessible name rather than CSS selectors.

---

## 6. Questions for the author

1. **Bootstrap secret (F1):** was `Bootstrap:Secret` meant to be compared with an operator-typed value, or is presence alone the intended gate? If host access is the real trust boundary, should the design doc say so and drop the secret?
2. **Admin recovery:** what is the approved procedure when the only Admin forgets their password or is locked out? Should there be a protected `--reset-admin-password` command?
3. **Admin MFA:** is two-factor authentication planned for the Admin role? `CheckPasswordSignInAsync` followed by `SignInAsync` would skip 2FA if it were enabled later.
4. **Rate limiting (F2):** may we use the built-in `Microsoft.AspNetCore.RateLimiting` middleware (shared framework, no new package)? What are the deployment's reverse-proxy and forwarded-header settings?
5. **Revoke semantics:** the contract returns `404` for missing *and* non-revocable invitations. Is that deliberate (to avoid leaking whether an id exists), or would `409` for "exists but not revocable" be better for admins? Should `RevokedByUserId` be recorded for auditing?
6. **Multiple Admins:** will there ever be more than one Admin? If so, should any Admin be able to revoke any invitation, and is there an audit requirement?
7. **PostgreSQL (F6):** is there a plan and timeline to run the concurrency tests against PostgreSQL before production, and to decide the retry policy?
8. **Session lifetime (F10):** what Admin session length and idle timeout are acceptable?
