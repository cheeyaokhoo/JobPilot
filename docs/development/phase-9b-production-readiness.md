# Phase 9B · PostgreSQL and production readiness

18 December 2026 · Windows x64 · master 992f88f plus local changes.

**Local production rehearsal PASS. Overall PARTIAL. Cloud deployment BLOCKED.** The Free site, cloud database, hosted proxy and public HTTPS were not contacted or changed. No paid API calls, live discovery, persistent scheduler activation or data import. No Phase 9C execution.

| Work | Verdict | Evidence |
|---|---|---|
| B01 Environment | PASS | No installed local PostgreSQL service/listener or server found. pgAdmin 4 and its bundled psql were present. Owner approved temporary EDB binaries |
| B02 Database | PASS | PostgreSQL 17.12, both fresh and checkpoint migrations, schema and API verification |
| B03 Business and concurrency | PASS | 131 dedicated PostgreSQL executions with synthetic fixtures |
| B04 Proxy compatibility | PARTIAL | Transaction pooling documented and code reviewed. Hosted behavior and TLS unverified |
| B05 Same origin | PASS | Framework-dependent Release, Kestrel HTTPS, real Chrome and React assets |
| B06 Configuration | PASS | Fail-closed startup checks, private runtime overrides and disabled defaults |
| B07 Security | PASS locally | Cookie flags, CSRF, owner isolation, unauthorized access, errors and invalid Host |
| B08 Data Protection | PASS locally | Encrypted key ring, retained session and protected address after restart in another directory |
| B09 Data strategy | PASS | Owner approved Option A (clean start). Global import requires separate approval |
| B10 Publishing | PASS locally | Repeatable package, IIS config included. Real IIS NOT RUN |
| B11 Resources | PARTIAL | Local samples only. No Free-plan load or recycle verification |
| B12 Regression | PASS | Final suites, builds, audits and EF checks below |

## Environment and storage

.NET SDKs 10.0.201 and 11.0.101 installed. .NET and ASP.NET Core 10.0.5 and 10.0.16 present alongside 11.0.1. Target net10.0. EF CLI 10.0.12 warns about runtime 10.0.16. Node 24.8.0 and npm 11.6.0. npm ci warned about Node engines including jsdom 31.0.1. Align to supported Node 24.15+ on the 24 branch and update EF tooling separately. Vite still reports a large chunk.

Verified [EDB Windows x64 PostgreSQL binaries](https://www.enterprisedb.com/download-postgresql-binaries), 17.12-4, SHA-256 a8cc32b7b87f849fe02f53a07a08f5f3fea1941bd607d347f1454e0502806a08. Temporary SCRAM cluster bound exclusively to 127.0.0.1 port 15439. No installed service or PATH changes. jp9b_template received all migrations from empty. jp9b_verify advanced through AddGlobalJobDiscovery (3), AddCompanyIntelligence (12) and 20261217034131_AddDailyDigest (13). These are schema checkpoints, not a historical import rehearsal. SQLite has an extra invitation timestamp conversion.

Catalog checks showed 39 public tables including EF history, 39 primary keys, 41 foreign keys, 88 indexes including 60 unique indexes, 59 timestamptz columns, six numeric columns and 74 text columns. Verified precise profile values and salary evidence JSON round trips. Test clones verify the effective Npgsql endpoint, database and pending history before use. The production smoke clone jp9b_smoke contained two synthetic identities and 620 jobs. Verified identity before startup and active application connection on both launches. No synthetic records were put in development SQLite.

Actual SQLite before and after SHA-256 855BE8ABC68AC88BB44A40DA1C2F514ABFE6DBBA150DB7E5B125B5DA7E39F10A. Empty WAL, unchanged SHM, integrity ok, zero foreign-key errors.

## Regression and corrections

Reused Phase 8 baseline. The first PostgreSQL fixture guard checked an unopened connection's Host property, which was null. It now validates the parsed connection before opening and queries current_database afterward. A broader diagnostic run passed 169 of 178. Two concurrent redemptions produced 500s under serializable conflicts, five cross-source cases reopened SQLite, one invitation fixture had nonzero offsets and one company report observation lacked its report. All nine focused regressions then passed. The first cross-provider changes caused three ordinary suite failures. The final solution keeps native PostgreSQL timestamps, normalizes invitation values to UTC, tests one microsecond on PostgreSQL versus a tick on SQLite, and protects the two company reads with a short snapshot transaction. The existing invitation semaphore covers both issuance and redemption on both providers without reducing isolation. No schema or dependency changes.

| Final check | Pass | Fail | Skip |
|---|---:|---:|---:|
| Release backend, ordinary SQLite/provider-neutral lane | 637 | 0 | 0 |
| Frontend, Vitest maxWorkers=3 | 493 | 0 | 0 |
| Dedicated PostgreSQL lane, Debug | 131 | 0 | 0 |

1,130 ordinary tests. The 131 PostgreSQL executions reuse scenarios and are reported separately. No focused runs, exploratory runs or memory probes added to the totals. The dedicated selection covers Identity (21), profile privacy and numeric persistence (2), Explorer (53), global discovery (16), personal management (10), matching including Digest (22), multi-day simulation (1), commute (5) and company publication (1). SQLite-only migration fixtures and raw SQLite trigger tests are not universal provider tests. The PostgreSQL Digest rollback test forces a failing check constraint. The company test uses an isolated fake transport only.

Verified invite issuance, capacity, registration and competing redemptions, login/logout, personal notes and interview ownership, literal filters, paging, deduplication, lifecycle and links, evidence persistence, fake Hybrid and RuleOnly, cache and concurrent budget debits, encrypted commute origin and transient estimates/preview, shared company reports and failed refresh retention, Digest history, recovery, uniqueness, atomic rollback and immutable snapshots. These are controlled single-instance scenarios, not proof against all possible serialization conflicts.

Release solution build zero warnings/errors. TypeScript and Vite passed. NuGet audit with transitives found no vulnerable packages across seven projects. npm audit zero. Both EF model snapshots matched and PostgreSQL migration SQL generated through 13 commits. Git whitespace check passed.

## Package and HTTPS evidence

Final package on the verification machine at `C:\Users\USER\JobPilotPackages\phase9b-final`. Use [publishing and verification instructions](../deployment/monsterasp-deployment-guide.md). The framework-dependent output has generated in-process IIS web.config, API binaries, safe defaults and wwwroot. The initial package check mistook SQLite provider assemblies for databases. The corrected check distinguishes file extensions. The first negative Host probe reused its invalid header, corrected by starting a separate client session.

Started the final output in Production at https://127.0.0.1:15443 and again from a separate copy with the same private test ring. Loopback clients accepted the temporary self-signed HTTPS certificate for the test. Public trust was not tested. Rejected missing database settings and explicit SQLite. Health, assets and all current production route patterns served correctly. Unknown API, development docs, appsettings and missing assets returned 404. Invalid host and missing antiforgery token returned 400. Anonymous Digest returned 401. Chrome verified secure HttpOnly Auth (Lax) and XSRF (Strict), default landing, logout, deep-link login return and reload with zero external attempts. Admin could not read the user's synthetic address. A temporary table rename solely in the disposable smoke clone produced a generic 500 and was reversed. Re-read succeeded. Checked selected log files for synthetic secrets and address. Verified encrypted key XML, retained cookie, address decryption, logout and subsequent 401 after redeployment. No real credentials in the package.

## Resource estimates

Windows process working set sampled after responses, peak via PeakWorkingSet64. Final Kestrel run measured 133.8 MiB at health, 138.8 after authentication, 149.6 after Explorer and 158.7 after two seconds idle, peak 158.8. New process measured 135.4 at health and 141.9 after session recovery and logout. Short samples do not establish steady state. Separate Release testhost peak samples at 200 ms intervals were 82.1 MiB for local Hiredly card parsing and 194.0 MiB for fake Hybrid matching with Digest. Testhost includes test framework, EF and fixtures. These values are neither additive nor IIS measurements.

Watch full-catalogue candidate materialization, EF tracking, DOM/JSON parsing, report payloads, overlapping workers and process recycling. Keep one instance, schedules off, paid keys absent, constrained connections and one supervised workflow at a time. Digest caps at 20 published and 40 prepared picks. Observe actual process memory, private bytes, cold starts, quota usage, logs and database growth before allowing traffic. The temporary cluster's many fixture clones also made shutdown slower than the default pg_ctl wait. The server confirmed a clean shutdown after the final checkpoint. The disposable cluster, temporary binaries, test certificates, test-only key ring, synthetic accounts and intermediate packages were removed. Existing keys and backups were untouched.

## MonsterASP evidence and owner decisions

Official documentation checked 2026-12-18.

- [PostgreSQL connection guide](https://help.monsterasp.net/databases/postgresql/connect) documents distinct local and remote addresses and transaction-mode PgBouncer on both. This does not identify either TLS terminator or prove encryption of the second hop. Owner-reported remote pgAdmin Require with pg_stat_ssl false remains unresolved. Require full certificate verification and written clarification of both legs before cloud use.
- [Free hosting](https://www.monsterasp.net/ASP.NET-Freehosting/) advertises 256 MB RAM, 5 GB web space, a 1 GB database and support-request HTTPS. No assumption of automatic backups. Owner reports EU, 1,024 MB database capacity and an empty cloud database. No independent cloud check.
- [.NET 10 hosting](https://www.monsterasp.net/.NET10-Hosting/) describes platform support. Verify the assigned website runtime, IIS module, worker limits and ACLs separately. [Idle behavior](https://help.monsterasp.net/websites/configuration/always-running) describes a three-hour idle timeout. [Process monitoring](https://help.monsterasp.net/control-panel/monitoring/processes) covers recycling. Never depend on Free for reliable unattended scheduling.

Owner decisions before a later phase include HTTPS activation, verified database transport and DDL path, persistent protected key storage, backup and restore capability, and separate permission for cloud access and deployment. [Architecture and import estimates](../architecture/phase-9-deployment-architecture.md). The earlier browser timing observation and historical intermittent frontend company test remain Beta follow-ups. No purchase or Phase 9C work.
