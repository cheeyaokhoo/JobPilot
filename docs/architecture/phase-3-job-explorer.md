# Phase 3B Job Explorer

[HTTP contract and Claude handoff](../api/phase-3-job-explorer-contract.md)

The authenticated minimal API validates transport strings against ExplorerOptions, then passes a typed ExplorerQuery to a scoped IJobExplorer. JobExplorer reads shared tables without tracking, calls no network services and uses one TimeProvider instant. No profile, user identifier, discovery execution, schema change or write path is required.

## Mapping and policy

- Job provides ID, display text, nullable employment and arrangement, first discovery and normalized company/location keys. The identity normalizer removes punctuation and company suffixes. Search therefore checks display text, including literal technical symbols. No independent skills or requirements field exists. Only detail returns description. Angle brackets are replaced with fullwidth characters in this untrusted text. Always render as text.
- JobSource.Code and Name identify platforms even when disabled. google_jobs represents the DiscoveryRun channel, excluded from source options. DiscoveryRun has operational counters and no publication or verification authority. Source filtering uses existence and never narrows the evidence used for rollup.
- JobSourceListing supplies maximum known SourcePublishedAt, maximum LastVerifiedAt and individual SourceExpiresAt. JobLifecycle.Evaluate and Rollup enforce per-source windows and terminal evidence. Job.Status and LastSeenAt alone cannot verify a job. Listing-local eligibility and preserved query parameters come from ApplicationLinks.Select. No additional employer trust is granted.
- ListingSalaryEvidence.Select resolves a single tuple including conflicts. Production applies no optional low monthly cutoff. Legacy text retains the evaluator's warning. A cached amount alone or unreadable evidence yields Unknown with LegacyEvidenceIncomplete. A conflicting selection may have no winning wording. Genuine absence remains NotDisclosed.

## Cost and provider boundaries

Use a short transaction for a consistent scan and page hydration (SQLite serializable, PostgreSQL repeatable read). Concurrent writes may wait on SQLite. Across separate requests data can change. SQL filters source, category and text before scanning Guid-ordered batches of 256. SQL lower/contains handles ASCII phrase matching. Unicode phrases use ordinal ignore-case in bounded batches because SQLite lower is ASCII-limited. Company/location also use pre-normalized invariant keys. Database collation and punctuation can affect accented display text. No interpolated SQL.

For each batch join listings to sources, evaluate UTC dates and dynamic state in memory, and keep compact ordering keys for matches. Salary or eligibility filters require their respective evidence over candidates. Default browsing defers both documents to page hydration. The final page rematerializes at most 100 display rows and related evidence, trading bounded re-evaluation for avoiding retention of all payloads. Exact totals require scanning survivors even on page one. For N candidate jobs, L listings and M matches, ordinary traversal costs O(N + L) plus evaluator costs and up to O(M log M) ordering. Salary conflict comparisons can be quadratic within a job. Memory scales with M keys and one batch including its listings. No truncation or per-job SQL. Cancellation propagates through EF and the candidate loop.

Before production exercise Npgsql Guid comparison and ordering, enum collection translation, Unicode collation, timestamptz round trips and concurrent updates under repeatable read. SQLite uses converted UTC ticks. Date arithmetic and decimal comparisons stay outside SQL. Inspect plans and lock duration at larger volumes before proposing indexes or persisted projections.
