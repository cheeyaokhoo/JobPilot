# Personal job management

[Phase 4C HTTP handoff](../api/phase-4-personal-job-management-contract.md)

## Ownership and schema

One private aggregate per Identity subject and global Job. No personal navigation or lifecycle side effects were added to global entities. The endpoint resolves UserManager.GetUserId from the authenticated principal. All personal reads start with UserJobs.UserId, including history and interview subqueries. A round update matches both its ID and the application found under that owner and job. Admin uses the same scope. Mutations use the existing anti-forgery middleware. No owner selection, outbound URL access or note logging. Explorer and My Jobs responses are private, no-store.

| Table | Invariants and indexing |
| --- | --- |
| UserJobs | UUID PK, required Identity FK with cascade, required Job FK with restrict. Unique UserId + JobId, indexes on JobId and UserId + UpdatedAt. Check forbids simultaneous saved and ignored. Nullable SavedAt, IgnoredAt and PersonalNotes. |
| JobApplications | UUID PK, unique required UserJobId, Status, original AppliedAt and current StatusChangedAt. |
| JobApplicationStatusHistory | UUID PK, required JobApplicationId + ChangedAt index, PreviousStatus and NewStatus. Append only through the API. |
| JobInterviews | UUID PK, required JobApplicationId, indexed together with Status and ScheduledAt. InterviewType, optional LocationOrMeetingLink and Notes. |

UserJobs, JobApplications and JobInterviews have CreatedAt and UpdatedAt. UUIDs are generated in the domain. Personal timestamps use UTC DateTime with SQLite TEXT and PostgreSQL timestamptz. The materialization converter restores UTC kind. Existing discovery offset conversions are unchanged. Successive application events advance at least one microsecond to preserve ordering under equal clock readings. Status and type values persist as integer enums. Preserve ordinal assignments in future changes.

Deleting the owner cascades through personal jobs to applications and dependent rounds and history. Global Job deletion is restricted while any UserJob exists. Neither can be deleted through these endpoints. Neutral rows and corrected applications persist. Cancellation changes a round in place.

## Concurrency and queries

One short write transaction covers owner lookup, mutation, history and SaveChanges. SQLite uses the provider's immediate writer transaction. PostgreSQL uses READ COMMITTED and a parameterized FOR UPDATE on the existing Identity owner before reading the aggregate. This serializes concurrent first inserts and dependent changes for a single owner. Different owners need no shared application lock. Uniqueness and flag checks remain database safeguards. Failure disposes the transaction without commit. The cross-table ignore rule is enforced in the serialized write path. Direct SQL writers must respect the same invariant. No transaction spans external calls.

My Jobs uses an owner predicate, optional SQL filters, stable time and JobId ordering, count then bounded pagination before loading global summaries. Each page includes all rounds for its selected jobs. Summary uses a fixed set of counts under one snapshot. Explorer excludes ignored IDs in the candidate query, joins the owner's state at page hydration and retains the Phase 3 evaluators. Direct detail includes owner state even when ignored. Global results never contain notes or interviews. SQLite lower-case matching is limited for accented text. Revisit round volume and query plans at production scale.

## Migration runbook · requires owner approval

The owner approved the local SQLite upgrade on 2026-12-15. [Phase 4 acceptance](../development/phase-4-acceptance.md) records the backup, upgrade and startup checks. Other existing databases require separate authorization. Startup never migrates.

1. Stop API, scheduler and all other writers. Record migration history, counts and integrity checks. Use SQLite online backup (sqlite3 .backup, including committed WAL data) to a fresh protected path. Verify the backup opens, PRAGMA integrity_check returns ok, PRAGMA foreign_key_check returns no rows and source/job/user counts match. Retain its SHA-256 and test the upgrade on a separate copy first.
2. From the repository root after a successful build, explicitly select the approved database. The following PowerShell commands are for later execution only.

```powershell
$env:ConnectionStrings__Default = "Data Source=$PWD\backend\JobPilot.API\App_Data\jobpilot.db"
try {
    dotnet ef database update 20261215012321_AddPersonalJobs --project backend/JobPilot.Migrations.Sqlite --startup-project backend/JobPilot.API --context JobPilotDbContext -- --provider Sqlite
    if ($LASTEXITCODE) { throw 'Migration failed' }
} finally {
    Remove-Item Env:ConnectionStrings__Default
}
```

3. Recheck migration history, database integrity, foreign keys, preserved counts and initially empty personal tables before restarting. On failure keep writers stopped, preserve failed files for diagnosis and restore the verified backup as a consistent database without mixing sidecars. Avoid downgrade after personal writes because Down drops all four tables.
4. PostgreSQL needs a separate authorized target and verified pg_dump/restore backup. Generate review SQL offline with the command below. Later, with the target supplied via secure ConnectionStrings__Default, use the second command only after approval and disposable runtime verification.

```powershell
dotnet ef migrations script 20261214124358_AddApplicationUrls 20261215012326_AddPersonalJobs --project backend/JobPilot.Migrations.PostgreSql --startup-project backend/JobPilot.API --context JobPilotDbContext -- --provider PostgreSQL
dotnet ef database update 20261215012326_AddPersonalJobs --project backend/JobPilot.Migrations.PostgreSql --startup-project backend/JobPilot.API --context JobPilotDbContext -- --provider PostgreSQL
```

PostgreSQL execution, lock contention, serialization, timestamp precision, nullable sort order and transaction rollback require server tests before deployment.
