# JobPilot operator guide · local rehearsal only

Cloud deployment, cloud connections, purchases, migrations and data transfer are outside this approval. Use the Free plan only for a supervised smoke test after separate authorization. Read the [architecture](../architecture/phase-9-deployment-architecture.md) and [results](../development/phase-9b-production-readiness.md).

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
| DataProtection__KeyDirectory | Existing private persistent writable directory outside every release |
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
2. Obtain written proxy TLS and certificate guidance for each endpoint and an approved migration route. Confirm trust chain, hostname, proxy-to-server protection, roles, limits, DDL and lock behavior. Do not use the remote endpoint on the website. Keep remote access restricted to approved maintenance.
3. Option A is approved for the initial deployment. Obtain separate authorization for cloud access and migration. Verify the target is empty before initializing schema and seeds. Stop on unexpected data. Never clear an existing database or import SQLite history or records. Quiesce writers and take an encrypted, independently restorable PostgreSQL backup including data and schema. Retain the prior package, config inventory and key material. Review generated migration SQL. Verify target identity and privileges before applying the reviewed PostgreSQL migrations once with the migration role. Never copy SQLite history. Verify constraints, seed rows and counts. Normal startup never upgrades the schema.
4. After approval only, replace the release while offline and preserve the key ring. Smoke-test HTTPS, health, static resources, sign-in, CSRF, owner isolation and browser refresh. Health alone does not establish database readiness. Confirm recovery after recycle, log redaction, bounded retention, working set and database growth. Keep paid features, research and schedules disabled. Do not rely on unattended execution on Free.
5. On failure stop traffic and writers. Save sanitized diagnostics. Revert to a known compatible package only after confirming schema compatibility. Database restoration needs separate approval, a tested backup and reconciliation of intervening writes. Never automatically downgrade a live schema or overwrite keys. Free hosting requires an independently verified backup and restore process before storing real personal data.
