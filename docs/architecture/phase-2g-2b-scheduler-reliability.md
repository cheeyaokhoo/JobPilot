# Phase 2G.2B — Scheduler reliability and concurrency

## Execution ownership

Previously the direct service had private per-source gates, generic discovery queued entire runs, Google discovery queued persisted runs and smoke bypassed that gate. The scheduler could mark an active run failed based on age alone. A timer firing early could initiate work before its slot. Google persisted a global job before its listings without an enclosing transaction.

DiscoveryExecution is a singleton in the application's DI root. Each case-insensitive source code has at most one disposable lease. TryEnter rejects overlaps immediately. No queue, nested acquisition or parallel scheduling is added. DirectSourceDiscoveryService, generic RunSourceAsync, JobStreet enrichment and GoogleJobsDiscoveryService acquire at the execution boundary. The scheduler does a preliminary read-only database check. Persisted execution acquires its lease and checks the database again before starting. All exits release the lease. Independently constructed test services must share the same coordinator to represent one application.

Google acquires google_jobs before the Account API, budget decision, attempts, persistence and reporting refresh. The service supplies the internal account snapshot to the adapter. Standalone enumeration owns the lease when no snapshot was supplied. This covers smoke and the PowerShell wrapper. Busy persisted runs return Skipped. Busy smoke reports a blocked operation. Neither starts an account check. Account-only diagnostics remain independent. The [quota policy](phase-2g-2a-serpapi-quota.md) is unchanged.

## Timing and recovery

The disabled-by-default scheduler uses ISchedulerClock and Asia/Kuala_Lumpur. UTC 04:00 and 10:00 correspond to noon and 18:00. Startup chooses the first strictly future slot, even when starting exactly at a boundary. An already waiting loop runs at the boundary, waits again on early wake, accepts exactly ten minutes late and skips later wakes. Process restarts and slow runs never replay passed slots. Duplicate configured times and source codes are collapsed. Sequential execution retains the existing host delays and source budgets. Exceptions are isolated per source. Shutdown cancellation propagates.

A Running row aged exactly 180 minutes still blocks by default. Older rows cease to block. The scheduled outcome reports ignored records. No ownership field exists, so the guard preserves their status and history. An old Running row alone is not proof of live work. The local lease still rejects duplicates for a long-running owner. Operators should inspect old rows if needed.

## Persistence and verification

Generic and direct persistence use a short serializable transaction per listing. Google now uses one per grouped result, including global fields, listings, salary, destination evidence, lifecycle rollup and cached status. Run accounting is separate. A failed unit rolls back and clears tracked changes before continuing. Previous successful results remain committed. Evidence is read again inside transactions and an older verified detail observation cannot replace a newer one. Incremental touches use one database-only batch transaction. Enrichment reads and writes in a short transaction per result or attempt. No HTTP or crawl delays are inside those transactions.

Offline tests pause fake HTTP at preflight and search, cancel during polite delay and SQLite persistence, simulate early and late wake-ups, and inject SQLite listing and rollup faults. They exercise separate scopes and stale contexts. One host with a single DI root is required. CLI processes have separate leases. Running-row checks are separate from insertion. External quota consumers, reporting lag, clock changes across restarts and independent processes remain limitations. PostgreSQL rollback, concurrent writers and serialization failures require authorized runtime testing. Long-duration hosting and live discovery remain outside this verification.
