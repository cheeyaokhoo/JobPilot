# JobPilot operator guide · Phase 9C

For an existing installation through AddDailyDigest, proceed to the [scheduler upgrade](#discovery-and-digest-smoke-test). For a fresh installation apply the original 13 migrations first, then the scheduler upgrade. Apply the [commute evidence upgrade](commute-reliability.md) after the scheduler migration and before starting this release.

## Discovery and Digest smoke test

### Upgrade and activate

1. Back up PostgreSQL and the current package. Confirm the assigned database and public schema, stop writers and keep one IIS instance. Start with both schedulers disabled. Avoid the first activation within ten minutes after an old-version run because earlier releases have no slot claims.
2. In pgAdmin with VerifyFull, check the latest migration below. For a database through `20261217034131_AddDailyDigest`, execute [the incremental PostgreSQL script](discovery-schedule-slots.sql) as a single operator. Stop on errors. Verify `20261221060315_AddDiscoveryScheduleSlots` and the table, then apply the [commute evidence upgrade](commute-reliability.md) before publishing. The API never migrates on startup. Local SQLite requires its own explicit EF update through `20261221094000_AddWorkplaceEvidence` using the [local setup](../../README.md#getting-started).
3. From the repository root in PowerShell 7 run `./scripts/Publish-JobPilot.ps1 -Output "$HOME/JobPilotPackages/scheduler-$(Get-Date -Format yyyyMMddHHmmss)"`. Publish the resulting folder contents to the IIS application root while offline, preserving private settings, certificates and key storage. Start the application and verify health and sign-in. On rollback stop the new worker, disable scheduling and restore the prior package. Preserve slot history.
4. Check the database switches below. Enable only approved source codes through the owner's operator process. Where a protected shell with the same Production settings is available, stop the web worker and run `dotnet JobPilot.API.dll --discovery-source --code hiredly --enable` from the published directory for an approved Hiredly test. Repeat the read-only source query. New databases seed every source disabled.
5. Verify the selected source also has its scheduler entry enabled in `Discovery:Scheduler:Sources`. Direct adapters cover hiredly, ricebowl and maukerja. Keep myfuturejobs disabled. For paid Google Jobs, independently enable the google_jobs database row, scheduler entry and `Discovery__GoogleJobs__Enabled=true` only with live usage approval. Supply `SerpApi__ApiKey` privately. Google Jobs defaults off in Production.
6. Set `Discovery__Scheduler__Enabled=true` for scheduled testing. Use `DailyDigest__SchedulerEnabled=true` separately for Digest testing. Leave `Discovery__DeepSeekEnrichment__Enabled`, `Matching__Enabled`, `GoogleMaps__Enabled`, `GoogleMaps__PreviewEnabled` and `CompanyResearch__Enabled` false unless separately approved. Store any needed `DeepSeek__ApiKey` and `GoogleMaps__ApiKey` in private host settings. Never place values in commands, browser variables, logs or screenshots.

### Observe a controlled slot

Set both `Discovery__Scheduler__Times__0` and `Discovery__Scheduler__Times__1` to the same future Malaysia HH:mm, for example 14:35 if it is now 14:25. Both indices must be replaced. The worker deduplicates equal times. This setting repeats daily until removed. The default `Discovery__Scheduler__TimeZone` is Asia/Kuala_Lumpur and `Discovery__Scheduler__MissedRunToleranceMinutes` is 10.

Recycle once, request the site and confirm startup before the slot. Check the restricted host application log. The package enables Information only for the Discovery scheduler over the default Warning threshold. If overridden, set `Logging__LogLevel__JobPilot.Infrastructure.Discovery.Scheduling.DiscoverySchedulerService=Information`. Confirm the host captures that category. Look for activation, effective times, next UTC/MYT, start, source skip reasons and completion. Eligible counts non-skipped outcomes including failures. Check status separately. All skipped produces a warning even if no source run was inserted.

After observing the slot, disable scheduling during changes, remove both temporary time variables and any temporary tolerance, zone and logging overrides. Restore the approved switches, recycle and warm the site. Confirm 12:00 and 18:00 MYT (04:00 and 10:00 UTC). Re-enabling inside tolerance can immediately claim the latest unprocessed normal slot. Restarts never retry an existing claim, including Skipped or Failed. Investigate unfinished Claimed rows before any manual follow-up.

IIS idle shutdown and recycling stop in-process scheduling. Free hosting has a documented three-hour idle timeout and no AlwaysRunning. Verify actual recycle history, preload and log access with the host. A restart more than ten minutes late misses the default slot. Recovery cannot wake a sleeping pool.

### Manual operations

Use a protected operator shell with verified Production settings and the web worker stopped, away from scheduled slots. From the published directory run `dotnet JobPilot.API.dll --discovery-run-all --sources hiredly --max-requests 5` for an approved direct source. Always specify a valid code. The shared runner checks source switches, active runs and adapter limits. For separately approved Google Jobs use `--sources google_jobs` with the same run-all command. Its SerpApi budget is independent of the direct crawl request limit. Avoid the standalone Google smoke/run commands for eligibility testing. Inspect outcomes and SQL even on exit code zero. Manual runs have no schedule claim. A separate CLI process cannot share the IIS in-memory lease. Without shell access use the controlled schedule above.

Daily Digest has no operator force command. Use an eligible unlocked test account with a valid Search Profile and enable Digest in settings on a weekday from 07:45 to before 18:00 MYT. A settings wake or the 30-second worker tick can prepare today's missing report. Publication begins at 08:00. A failed first attempt is eligible for one automatic retry after five minutes within the window. Check run counts before waiting. A published Digest, including an empty one, is final for that user and date. Test with a different eligible account or the next weekday. Never delete history to force a rerun.

### Read-only verification

```sql
SELECT current_database(), current_schema();
SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1 DESC LIMIT 2;
SELECT "Code", "IsEnabled" FROM "JobSources" ORDER BY 1;
SELECT "SlotUtc" AT TIME ZONE 'Asia/Kuala_Lumpur' AS "SlotMYT",
       "Status", "Eligible", "Skipped", "ClaimedUtc", "FinishedUtc"
FROM "DiscoveryScheduleSlots" ORDER BY "SlotUtc" DESC LIMIT 10;
SELECT s."Code", r."Status", r."StartedAt", r."CompletedAt"
FROM "DiscoveryRuns" r JOIN "JobSources" s ON s."Id" = r."JobSourceId"
ORDER BY r."StartedAt" DESC LIMIT 20;
SELECT (SELECT count(*) FROM "Jobs") AS jobs,
       (SELECT count(*) FROM "JobSourceListings") AS listings;
SELECT "DigestDate", "Status", count(*) FROM "DailyDigestRuns"
GROUP BY 1, 2 ORDER BY 1 DESC LIMIT 10;
SELECT "DigestDate", count(*) FROM "DailyDigests" GROUP BY 1 ORDER BY 1 DESC LIMIT 5;
```

Confirm one claim per slot, expected outcomes, source history, catalogue changes where available and the next eligible Digest. A zero-job result alone does not prove that scheduling failed.

Owner-operated deployment only. No cloud action was performed during preparation. The following steps supersede the earlier hosting assumptions in the [9B results](../development/phase-9b-production-readiness.md). Free hosting is for supervised checks. Keep schedulers off.

## 1. Initialize PostgreSQL once, before publishing

Option A starts clean. Stop website writers and confirm you have a backup or recovery point. In pgAdmin use your verified remote address from the database panel, SSL mode VerifyFull and a trusted certificate chain. Never assume the internal website hostname works remotely. Check the selected database, server and role against the panel. Run this separately first.

```sql
SELECT current_database(), current_user, current_schema();
SELECT tablename FROM pg_tables WHERE schemaname = 'public' ORDER BY 1;
```

Expect db88828, your assigned role, public schema and no application tables. Stop on unexpected data. Open [phase-9c-postgresql.sql](phase-9c-postgresql.sql) in Query Tool, use auto-commit and run the whole file once with no selection. Only one operator may migrate. Do not wrap it in a second transaction, pause inside a transaction or enable migrations in the publish profile. Check Messages for errors. For command-line use with a verified, securely configured connection, use `psql -X -v ON_ERROR_STOP=1 -f docs/deployment/phase-9c-postgresql.sql`.

Support confirms both endpoints use transaction-mode PgBouncer with no direct access. TLS ends at the pooler. An internal pg_stat_ssl false is expected and does not validate the client connection. Use VerifyFull with the system trust store for the Let's Encrypt certificate. Do not bypass a trust or hostname error. The script uses 13 explicit transactions with history guards and anonymous DO blocks. No session advisory locks, session SET, prepared statements, temp tables or LISTEN/NOTIFY are required. Keep the connection active while executing. The pooler terminates transactions idle over five minutes. Hosted DDL permissions and proxy behavior remain untested.

```sql
SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1;
SELECT count(*) FROM pg_tables WHERE schemaname = 'public';
SELECT "Code", "IsEnabled" FROM "JobSources" ORDER BY 1;
SELECT (SELECT count(*) FROM "Jobs") AS jobs,
       (SELECT count(*) FROM "JobSourceListings") AS listings,
       (SELECT count(*) FROM "Companies") AS companies,
       (SELECT count(*) FROM "AspNetUsers") AS users;
SELECT "Name" FROM "AspNetRoles" ORDER BY 1;
```

Expect 39 application tables including history and 13 [migration IDs in order](../development/phase-9c-preparation.md). Sources google_jobs, hiredly, indeed, jobstreet, maukerja, myfuturejobs, other and ricebowl are all disabled. Jobs, listings, companies and users are empty. Roles are initially empty. The API provisions Admin and User on first startup, without creating accounts.

On failure stop, roll back an open failed transaction and reconnect. Compare the committed prefix with the expected list and inspect schema objects. Correct the cause before resuming the same reviewed file. History guards cannot repair schema drift. If unexpected objects or records exist, stop for review. Never delete history rows, clear tables or restore automatically.

## 2. Configure the website privately

### Windows PFX import failure after first deployment

The first Web Deploy and database initialization are owner-reported complete. Do not rerun SQL. A password error during ReadCertsAndKeys differs from a failure at ImportPfx after parsing. First check the uploaded file size/hash against the intended export if available, read permission and the configured relative path. Ask support for the native HRESULT, the availability of the Microsoft Software Key Storage Provider for this worker identity and any CNG policy restrictions. Do not send keys or secrets. If support resolves native import, keep the original PFX and path. A configuration-only host fix does not need a republish.

If native PFX import remains blocked, use the same certificate and private key in an encrypted PEM bundle with this revised build. Use PowerShell 7.6+ on your own trusted workstation in a private directory outside Git and publish output. Do not use Windows PowerShell 5.1. The following reads only the chosen local export, prompts privately, writes a new file with an encrypted PKCS#8 key and compares the certificate before saving. Do not paste the password into a command. Close the shell after use.

```powershell
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath (Read-Host 'Local PFX filename')).Path
$dest = [IO.Path]::ChangeExtension($source, '.pem')
if (Test-Path -LiteralPath $dest) { throw 'Choose a fresh private directory' }
$secret = Read-Host 'PFX password' -AsSecureString
$cert = $rsa = $check = $stream = $null
try {
    $pw = [Net.NetworkCredential]::new('', $secret).Password
    if (!$pw) { throw 'Password required' }
    $cert = [Security.Cryptography.X509Certificates.X509CertificateLoader]::LoadPkcs12FromFile(
        $source, $pw, [Security.Cryptography.X509Certificates.X509KeyStorageFlags]'Exportable, EphemeralKeySet')
    $rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
    if (!$rsa) { throw 'RSA private key required' }
    $pbe = [Security.Cryptography.PbeParameters]::new('Aes256Cbc','SHA256',200000)
    $bundle = $cert.ExportCertificatePem() + [Environment]::NewLine + $rsa.ExportEncryptedPkcs8PrivateKeyPem($pw,$pbe)
    $check = [Security.Cryptography.X509Certificates.X509Certificate2]::CreateFromEncryptedPem($bundle,$bundle,$pw)
    if (!$check.HasPrivateKey -or $check.Thumbprint -ne $cert.Thumbprint) { throw 'Certificate mismatch' }
    $stream = [IO.File]::Open($dest,'CreateNew','Write','None')
    $bytes = [Text.Encoding]::UTF8.GetBytes($bundle)
    $stream.Write($bytes,0,$bytes.Length)
} finally {
    foreach ($item in $stream,$check,$rsa,$cert,$secret) { if ($item) { $item.Dispose() } }
    $pw = $bundle = $bytes = $null
}
```

1. Preserve the original PFX, password and entire private/keys directory. Do not generate a new identity. Upload the encrypted bundle privately as /private/certificates/jobpilot-dataprotection.pem. Grant the worker read-only access.
2. Republish JobPilot.API in Release using the updated source. Keep the existing key directory and password. Change only **DataProtection__CertificatePath** to **../private/certificates/jobpilot-dataprotection.pem** and restart. Do not leave the old application serving requests with the PEM path. No migration or frontend change is needed.
3. Check startup, HTTPS health, CSRF and authenticated session after recycle. Verify any existing protected settings still decrypt. Check that private URLs remain inaccessible. If import still fails, stop and provide support the sanitized stage and HRESULT only. Retain the original files for rollback. Do not switch to MachineKeySet, DPAPI, unencrypted keys or automatic key regeneration.

### Original PFX configuration

Use the runtime settings below. Set AllowedHosts to `jobpilot.doasp.net`. The website connection uses host `db88828.databaseasp.net`, port 5432 and database `db88828`. Enter the assigned username and password privately from the panel. Never send the profile or credentials to chat. If the host cannot inject private settings securely, stop before publishing.

The owner reports that PostgreSQL initialization and the private PFX upload are complete. Skip initialization for this deployment. In the website's private environment settings enter these values without quotes, one per setting.

```text
DataProtection__CertificatePath=../private/certificates/jobpilot-dataprotection.pfx
DataProtection__KeyDirectory=../private/keys
```

The second setting is optional and matches the default. Set `DataProtection__CertificatePassword` separately to the existing PFX password. Keep the password out of Git, the publish profile and web.config. Both paths resolve from the ASP.NET Core content root (the website's /wwwroot), independent of process working directory. The File Manager path /private/... is root-relative on Windows and will be rejected. Fully qualified physical paths remain supported. Do not use drive-relative paths, device paths, symbolic links or junctions.

Grant the application read-only access to the PFX and create/write access for the sibling private/keys directory. Keep both outside the publish target. This RSA certificate wraps the key ring and is separate from public HTTPS. Private storage alone gives no guarantee of disk encryption. No DPAPI. Preserve the original PFX, password and ring across releases. Rebuild through Visual Studio Publish before using relative paths. Older packages require absolute paths.

## 3. Visual Studio Web Deploy

1. In the MonsterASP website panel confirm Web Deploy is enabled and download the website's Publish Profile into a private folder outside Git. Follow the [official Visual Studio instructions](https://help.monsterasp.net/websites/deploy/visual-studio).
2. Open JobPilot.slnx in Visual Studio with .NET 10 web tooling, Web Deploy and Node/npm on PATH. Stop Vite first because npm ci replaces node_modules. Right-click **JobPilot.API → Publish → Import Profile**, then select the downloaded .publishSettings file. Do not publish the frontend separately.
3. Set **Release**, net10.0, framework-dependent. Confirm the site supports the .NET 10 IIS hosting bundle. Review server `site119095.siteasp.net:8172`, IIS site `site119095`, destination `https://jobpilot.doasp.net` and mapped site root `/wwwroot`. Retain the imported endpoint. Do not append a second website root to the IIS site name.
4. Disable database publishing, connection-string replacement, migrations and removal of extra destination files. Preview files. Only the mapped website root receives the application, web.config and nested wwwroot/assets. Never sync a parent directory or private storage. Stop on unexpected credentials, databases or deletion operations. Do not bypass Web Deploy certificate checks.
5. Publish once. Request HTTPS activation from support for jobpilot.doasp.net if still pending. Until HTTPS works, do not log in, enter personal data or loosen cookie or redirect requirements.
6. After activation verify the public certificate, HTTP redirect, HTTPS /api/v1/health, /login, refreshed /jobs and /daily-digest, asset loading and anonymous 401 on /api/v1/daily-digest/today. Unknown API routes and /private/keys/ must return 404. Confirm CSRF, secure cookies, login/logout and a recycle with an authorized account when available. Do not create an Admin through SQL. Confirm a supported secure bootstrap channel if console access is unavailable.

Free plan limits supplied by the owner are 256 MB RAM, 1 GB database and three hours of idle time. AlwaysRunning is unavailable. Check cold starts, memory and logs. Do not rely on unattended scheduling.

## Development and PostgreSQL verification

Keep Development on SQLite with the normal launch profile. Run `dotnet run --project backend/JobPilot.API` and `npm --prefix frontend run dev` separately. Use only a guard-verified disposable target for integration as specified in AGENTS.md. The SQLite and PostgreSQL histories are independent.

For the PostgreSQL test lane use a **new, isolated local cluster** with no other databases or clients. Requires a current supported PostgreSQL 17 x64 build with initdb, postgres, pg_ctl, createdb and psql. No Windows service is necessary. Use the [official EDB binaries](https://www.enterprisedb.com/download-postgresql-binaries) and check the published checksum. Use a clean PowerShell process without any inherited cloud connection, database service settings or provider keys. Use a private temporary directory outside Git. Set $bin to the binaries directory and $data to a new empty cluster path. Enter a fresh temporary password at the prompt and supply that same value to the process from a private source as JOBPILOT_TEST_PG_PASSWORD. Never put it in command history.

```powershell
& "$bin/initdb" -D $data -U jp9local -W -A scram-sha-256 -E UTF8 --locale=C
& "$bin/pg_ctl" -D $data -l "$data/server.log" -o "-h 127.0.0.1 -p 15439" start
$env:PGHOST='127.0.0.1'
$env:PGPORT='15439'
$env:PGUSER='jp9local'
$env:PGPASSWORD=$env:JOBPILOT_TEST_PG_PASSWORD
& "$bin/createdb" jp9b_template
& "$bin/psql" -X -d jp9b_template -c 'select current_database(),inet_server_addr(),inet_server_port(),version()'
```

Stop immediately on any error or identity mismatch. Point ConnectionStrings__Default exclusively at that empty database. The example uses an alphanumeric ephemeral password. Use a proper connection-string builder for special characters.

```powershell
$env:ConnectionStrings__Default="Host=127.0.0.1;Port=15439;Database=jp9b_template;Username=jp9local;Password=$env:PGPASSWORD;Pooling=false"
dotnet ef database update --project backend/JobPilot.Migrations.PostgreSql --startup-project backend/JobPilot.API -- --provider PostgreSQL
if ($LASTEXITCODE) { throw 'Migration failed' }
Remove-Item Env:ConnectionStrings__Default
./scripts/Test-PostgreSql.ps1
```

Close all template connections before running tests. The opt-in lane creates randomized databases from jp9b_template with a hardcoded loopback endpoint and verifies database identity. Expect many clones. Keep the entire cluster disposable. Do not set the test variable for the ordinary suite. After all test processes exit, stop the dedicated cluster with `& "$bin/pg_ctl" -D $data stop`, close the shell and clean up only this run's temporary files. Never reuse the cluster for development. For upgrade testing use a separate empty database and run the same update command with AddGlobalJobDiscovery, AddCompanyIntelligence and AddDailyDigest in order. Check migration history and data at every step.

## Release packaging

Use PowerShell 7 on Windows. Install an SDK supporting net10.0, the approved local EF tool and a Node version supported by the lockfile (e.g. 24.15+ on the 24 line). Start in the repository root with clean build inputs and no provider or database secrets. Vite variables are public. Do not put secrets in frontend environment files.

```powershell
./scripts/Publish-JobPilot.ps1 -Output "$HOME/JobPilotPackages/phase9b-$(Get-Date -Format yyyyMMddHHmmss)"
```

The output must be new. The script runs restore, npm ci, type checking and Vite, publishes Release framework-dependent, includes the generated IIS web.config and copies frontend/dist to wwwroot. Inspect the file inventory before release. Never upload the repository, development appsettings overrides, logs, databases, keys or backups. Do not replace the real production defaults with the example file. No production Node server. No self-contained package unless the host confirms that is necessary and supported.

## Runtime settings

Use private application environment settings. Never put live values in Git, web.config, screenshots or support tickets. Do not rely on local User Secrets on IIS.

| Variable | Requirement |
|---|---|
| ASPNETCORE_ENVIRONMENT and DOTNET_ENVIRONMENT | Production, consistent across processes |
| Database__Provider | PostgreSQL |
| ConnectionStrings__Default | Host and port from the **local access** panel for the hosted app, dedicated database/user, private password, SSL Mode=VerifyFull, trusted CA or Root Certificate if required, Pooling=false initially, Max Auto Prepare=0, Include Error Detail=false, Log Parameters=false |
| AllowedHosts | Exact hostname(s) separated by semicolons, no scheme, wildcard or port |
| DataProtection__KeyDirectory | Optional absolute or content-root-relative private directory. Default ../private/keys |
| DataProtection__CertificatePath / DataProtection__CertificatePassword | Protected private RSA PFX path outside releases and its separately managed password |
| Discovery__Scheduler__Enabled / DailyDigest__SchedulerEnabled | false |
| Discovery__GoogleJobs__Enabled / Discovery__DeepSeekEnrichment__Enabled | false |
| Matching__Enabled / CompanyResearch__Enabled / GoogleMaps__Enabled / GoogleMaps__PreviewEnabled | false |
| SerpApi__ApiKey / DeepSeek__ApiKey | Leave unset, along with all Maps keys |
| Logging__LogLevel__Default | Warning. Keep SQL command logs, sensitive diagnostics and IIS stdout logging off |

Use HTTPS-only public access. Bind the exact hostname and keep the existing Identity cookies and antiforgery configuration. No cross-origin frontend access or global forwarded-header trust. Never expose development Swagger. A valid TLS certificate for the website and a verified PostgreSQL certificate chain are separate requirements. The local trial used a self-signed test HTTPS certificate and loopback database exception only. Do not relax remote TLS to match pgAdmin Require.

Grant only the application identity read/write access to the key directory and read access to the wrapping key. Restrict operators and exclude web access, aliases and publish cleanup. Back up the encrypted ring, wrapping key and recovery password separately with access controls. Keep the discriminator stable. Allow normal framework key rotation, retain historical keys and test restoration before redeploying. Before changing the wrapping certificate arrange access to old decryption certificates and verify decryption in rehearsal. Old certificates may require a host certificate store or a reviewed multi-certificate configuration. Block rollout if storage, access controls, retention or recovery cannot be demonstrated.

## Host gates and rollback

1. Confirm .NET 10 ASP.NET Core Hosting Bundle and IIS in-process support, process architecture, permissions, single worker, private settings, memory and storage. Request Free HTTPS activation and verify the public certificate and HTTP redirect. Confirm recycle and idle behavior.
2. Apply the support guidance above. Confirm trust chain, hostname, roles, limits, DDL and lock behavior on the assigned endpoints. Do not use the remote endpoint on the website. Keep remote access restricted to approved maintenance.
3. Option A is approved for the initial deployment. Obtain separate authorization for cloud access and migration. Verify the target is empty before initializing schema and seeds. Stop on unexpected data. Never clear an existing database or import SQLite history or records. Quiesce writers and take an encrypted, independently restorable PostgreSQL backup including data and schema. Retain the prior package, config inventory and key material. Review generated migration SQL. Verify target identity and privileges before applying the reviewed PostgreSQL migrations once with the migration role. Never copy SQLite history. Verify constraints, seed rows and counts. Normal startup never upgrades the schema.
4. After approval only, replace the release while offline and preserve the key ring. Smoke-test HTTPS, health, static resources, sign-in, CSRF, owner isolation and browser refresh. Health alone does not establish database readiness. Confirm recovery after recycle, log redaction, bounded retention, working set and database growth. Keep paid features, research and schedules disabled. Do not rely on unattended execution on Free.
5. On failure stop traffic and writers. Save sanitized diagnostics. Revert to a known compatible package only after confirming schema compatibility. Database restoration needs separate approval, a tested backup and reconciliation of intervening writes. Never automatically downgrade a live schema or overwrite keys. Free hosting requires an independently verified backup and restore process before storing real personal data.
