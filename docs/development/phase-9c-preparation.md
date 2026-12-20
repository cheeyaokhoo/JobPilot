# Phase 9C · Visual Studio deployment preparation

19 December 2026. **Local preparation PASS. Owner reports first deployment completed, IIS startup blocked.** Owner actions are in the [deployment guide](../deployment/monsterasp-deployment-guide.md).

## Cloud certificate import follow-up

The deployment guide conversion script also passed locally on PowerShell 7.7.0 with synthetic inputs. Reopening the saved encrypted PEM confirmed a matching thumbprint and private key. Temporary files were removed.

Owner reports successful first Web Deploy, database initialization and local PFX password validation, followed by IIS 500.30 at ImportPfx. Historical local preparation results below predate that deployment. No cloud system, real key or password was accessed during this correction.

The [.NET 10 Windows loader](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/X509Certificates/X509CertificateLoader.Windows.cs) reassembles parsed bags and calls [PFXImportCertStore](https://learn.microsoft.com/en-us/windows/win32/api/wincrypt/nf-wincrypt-pfximportcertstore). EphemeralKeySet selects NO_PERSIST_KEY and ALWAYS_CNG_KSP. It avoids persistence but still requires Windows native import and cryptographic provider access. A missing file error there does not establish that the uploaded PFX was missing. A missing user profile alone is not a demonstrated cause. Native provider availability, worker permissions, host policy and export-specific interaction remain possibilities. Confirm the HRESULT with the host.

[New-SelfSignedCertificate](https://learn.microsoft.com/en-us/powershell/module/pki/new-selfsignedcertificate) DocumentEncryptionCert describes certificate usage. Neither this usage nor RSA 2048 establishes a defective export. [Export-PfxCertificate](https://learn.microsoft.com/en-us/powershell/module/pki/export-pfxcertificate) can vary chain, encryption and metadata. Omitting extended properties may simplify a bundle but cannot bypass native import. No evidence warrants changing the key pair, password algorithm or machine storage permissions.

ProductionHosting now separates file I/O from import, reports password/integrity failure for the Windows invalid-password HRESULT and avoids guessing on ambiguous errors. The explicit .pem path uses [CreateFromEncryptedPem](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509certificate2.createfromencryptedpem?view=net-10.0) to avoid the PFX import route. RSA operations still need a working host provider. The original PFX route stays ephemeral. No fallback on failure. See [owner conversion and deployment steps](../deployment/monsterasp-deployment-guide.md#windows-pfx-import-failure-after-first-deployment).

Local Release solution build passed with zero warnings/errors. 15 focused tests passed, zero failed or skipped (ProductionPathTests and SettingsIsolationAndProtection). Synthetic RSA PFX to encrypted PEM round-trip reopened the existing encrypted Data Protection ring and decrypted the test payload with a new service provider. Missing file, invalid password, malformed input, missing private key, missing encrypted PEM key and path guards were exercised. No actual MonsterASP compatibility claim. No full suites or cloud actions.

## Production Data Protection path compatibility

Owner-reported cloud database initialization and PFX upload complete. No remote verification or credential access during this change. Use `DataProtection__CertificatePath=../private/certificates/jobpilot-dataprotection.pfx` and the existing private password in `DataProtection__CertificatePassword`. Optional `DataProtection__KeyDirectory=../private/keys` matches the default. Both paths normalize against ContentRootPath. Application-root containment and reparse checks apply before loading the certificate or creating keys. Existing certificate wrapping, private key check, discriminator and protection purposes remain unchanged.

On Windows, Release solution build passed with zero warnings and errors. All 12 focused ProductionPathTests passed with ephemeral certificates, including normalized relative and absolute paths, invalid input, traversal into wwwroot, a junction parent, malformed PFX, incorrect password and missing private key. No unrelated full suite or publish rerun. The earlier local package predates this change. Publish from updated source and verify actual hosting ACLs, PFX loading and key persistence after recycle.

## Changes and verification

- JobPilot.API.csproj builds React through PublishReact after ComputeFilesToPublish, with npm ci, same-origin API base and a clean Vite dist. Release build ran zero frontend builds. The PowerShell and direct MSBuild releases each ran one. Publish-JobPilot.ps1 retains restore and file checks. No frontend source, lockfile or dependency changes.
- Local equivalent command from repository root using a new directory: `dotnet msbuild backend/JobPilot.API/JobPilot.API.csproj -t:Publish -p:Configuration=Release -p:PublishProtocol=FileSystem -p:SelfContained=false -p:PublishDir=C:\Users\USER\JobPilotPackages\phase9c-final`. Retained this final output. Generated in-process web.config, API and static files present. All Vite assets matched by hash. Inventory of 75 files and targeted text scan found no local database, secrets, profiles or key material. .gitignore excludes publishing profiles and parameter files. Never download credentials into the repository.
- ProductionHosting.cs defaults to the sibling private/keys directory with an optional absolute or content-root-relative override. No discriminator or purpose changes. Local HTTPS with temporary certificates and an isolated PostgreSQL database passed on two starts. Same encrypted ring file hash, key URL and unknown API returned 404, anonymous Digest returned 401. Health, CSRF, Digest, jobs, My Jobs, company and recommendation routes passed. This verifies local behavior only. The support-confirmed private folder cannot replace encryption or off-site backup.
- [Option A SQL](../deployment/phase-9c-postgresql.sql) generated with `dotnet ef migrations script 0 20261217034131_AddDailyDigest --idempotent --configuration Release --project backend/JobPilot.Migrations.PostgreSql --startup-project backend/JobPilot.API --no-build -o docs/deployment/phase-9c-postgresql.sql -- --provider PostgreSQL`. Initial execution exposed missing statement terminators in the two raw company backfill statements inside EF conditional blocks. Corrected the PostgreSQL AddCompanyIntelligence source without changing schema or IDs. Verified recovery from 11 committed migrations to 13 in jp9c_verify. Ran the corrected script twice on jp9c_clean with stop-on-error. Both passes produced 13 entries, 39 tables, eight disabled sources and no jobs, users or roles. First startup added Admin and User roles without changing migration history. Local PostgreSQL 17.12, 127.0.0.1:15439, no PgBouncer proxy. Existing transaction isolation, invitation gate and row locks retained. No automatic migration.
- Reused [9B](phase-9b-production-readiness.md) regression results (637 backend, 493 frontend and 131 separate PostgreSQL executions). No full rerun. Release API build zero warnings/errors. npm dependency engine warnings on Node 24.8, Vite chunk-size warning and EF tools 10.0.12 versus runtime 10.0.16 remain. Git whitespace checks passed. Development SQLite SHA-256 855BE8ABC68AC88BB44A40DA1C2F514ABFE6DBBA150DB7E5B125B5DA7E39F10A unchanged, empty WAL, unchanged SHM, integrity ok, zero FK violations. Temporary cluster, certificates, keys and intermediate package removed.

## Expected migration IDs

```text
20261117035028_InitialIdentityAndInvitations
20261125085221_AddSearchProfiles
20261208113906_AddGlobalJobDiscovery
20261212061558_AddGoogleJobsDiscoveryAndEnrichment
20261212073255_AddDirectSourceCrawling
20261214072945_AddListingLifecycleEvidence
20261214105838_AddSalaryEvidence
20261214124358_AddApplicationUrls
20261215012326_AddPersonalJobs
20261215062042_AddPersonalMatching
20261215182249_AddCommuteIntelligence
20261216160839_AddCompanyIntelligence
20261217034131_AddDailyDigest
```
