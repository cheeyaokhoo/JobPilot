# Commute reliability · BUG-008, BUG-009, BUG-010

## Owner-controlled deployment

Wait for release approval. No application startup migration. Use the existing [MonsterASP profile and private configuration procedure](monsterasp-deployment-guide.md). Never place credentials, database backups or private keys in the repository or web root.

1. From the repository root in PowerShell 7, stop Vite and create a new package. Confirm it contains the current API, migrations assemblies, source templates and frontend. Preserve the previous package.

   ```powershell
   ./scripts/Publish-JobPilot.ps1 -Output "$HOME/JobPilotPackages/commute-$(Get-Date -Format yyyyMMddHHmmss)"
   ```

2. Back up PostgreSQL and verify the backup. Stop writers, disable schedulers and take IIS offline. In pgAdmin use the assigned database with VerifyFull and a single operator. Confirm expected database, public schema and migration chain.

   ```sql
   SELECT current_database(), current_schema();
   SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 3;
   SELECT column_name, data_type, is_nullable FROM information_schema.columns
   WHERE table_schema = 'public' AND table_name = 'JobSourceListings'
     AND column_name = 'WorkplaceEvidenceJson';
   ```

3. If the latest is 20261217034131_AddDailyDigest, first run [scheduler SQL](discovery-schedule-slots.sql) and verify 20261221060315_AddDiscoveryScheduleSlots. If already at the scheduler version with no evidence column, run [workplace SQL](workplace-evidence.sql) as a whole. If already at 20261221094000_AddWorkplaceEvidence, verify and skip. Stop on any other state, inconsistent history or SQL error. Repeat the queries and require the new migration and exactly one nullable text column. Never run the PostgreSQL script on SQLite.

4. Publish the new package contents to the mapped IIS website root with existing private settings preserved. Disable database publishing, connection replacement and file deletion. Keep the private key ring, certificate and provider settings outside the package. Do not change provider limits. Bring one instance online. Check HTTPS /api/v1/health, sign-in, search, matching, daily digest and commute settings. Verify GETs spend no budget. Restore only previously authorized schedulers after checks.

5. If startup or reads fail, stop the worker and restore the previous application package. Retain both additive migrations and saved evidence. Dropping the column destroys collected evidence. Require another backup and explicit approval before a schema rollback.

## Historical jobs

Existing rows start with NULL evidence. A normal enabled direct-source run can update an existing listing by stable source identity or canonical URL. Recently touched cards may skip detail until RecentlySeenDays expires. Only a successful detail fetch can populate structured evidence. Listings that disappear, change IDs and URLs, or remain outside the selected pages may never refresh. Existing duplicate detection, including shared Ricebowl/MauKerja IDs, still applies. No guarantee for unstable identities.

After an ordinary authorized cycle, compare aggregate counts by source. Avoid printing evidence JSON. Check for unexpected job-count changes and review conflicts separately. If gaps persist, propose a separate bounded refresh of still-active missing records using existing budgets. No deletion, full crawl, forced run or automatic HQ lookup.

```sql
SELECT "JobSourceId", count(*) AS listings, count("WorkplaceEvidenceJson") AS with_evidence
FROM "JobSourceListings" GROUP BY "JobSourceId";
```

Presence of evidence does not imply route eligibility.

## Controlled Maps smoke test

Requires separate live approval, existing consent and budget headroom. Verify configuration privately, including GoogleMaps__Enabled and key presence. Keep preview disabled unless separately authorized. Turn off request-body, query-string and verbose HTTP capture. Use one synthetic owner account. Observe only operational statuses, unit counts and aggregate JobPilot.Commute metrics where a listener exists.

1. Record current daily/monthly debits. Pick a known city-only ad with no office evidence and a current ad with one verified numbered workplace. Save an approved test origin. City-only should return AreaOnly without Routes or origin calls.
2. Validate a public landmark and then the owner's privately entered address only with explicit consent. Each validation reserves one Geocode. Never paste the address into logs or tickets. Stop on mismatches, permission failures, unexpected debits or quota warnings. Do not retry automatically.
3. With the validated origin, request one numbered workplace. Expect one workplace Geocode, one origin Geocode and one Routes unit, positive duration and distance and a future weekday departure. No Routes debit if either end fails. Refresh and check that GET does not repeat work.
4. Only with extra authorization test an incorrect fictional house number (Unconfirmed or no candidate) and Matrix with two distinct verified destinations. Confirm actual debits, verify owner isolation and remove synthetic settings. Do not retain route payloads or residential coordinates. Record only checks actually performed.

See [build, validation and scheduler diagnostics](production-diagnostics.md) for temporary category overrides and controlled capture.
