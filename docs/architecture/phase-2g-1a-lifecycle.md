# Phase 2G.1A — listing lifecycle

The [design audit](../development/phase-2g-1-design-audit.md) describes the baseline. Previously the direct mapper discarded validThrough, Google links could mark a listing active, and the stored rollup could interpret Unavailable as expiry. This phase changes global discovery only. Link quality, user preferences and actions remain separate.

## Evidence at ingestion

The existing detail template health check precedes ExtractedJobMapper. Identity, title, employer and description must be present, and a supplied candidate ID must match. A successful HTTP response alone carries no authority.

- Hiredly supplies jobExpired and/or validThrough. Ricebowl and MauKerja supply their own JobPosting validThrough. A true expiry flag or a reached valid deadline establishes Expired. A future deadline or a false expiry flag with no date establishes Active on a complete matching document. Malformed timestamps do not establish expiry. An explicit true flag can stand independently.
- Accept ISO timestamps with Z or explicit numeric offset. No adapter documents a date-only cutoff, so date-only or offset-free values are unresolved. Never derive a deadline from publication. No reviewed adapter currently establishes explicit Closed or permanent removal. The transition component supports Closed when a trusted signal becomes available.
- A typed Verification carries the observation instant, status and optional deadline. The mapper uses the adapter's injectable UtcNow. Both direct persistence routes apply it to the matched listing only. Equal and older verifications are ignored. New positive evidence can reopen the same IDs, replacing the date or clearing an elapsed date. An omitted future deadline survives. Verification metadata is excluded from content hashing.
- Search links, sitemap touches and untyped source labels cannot verify a vacancy. Google observations preserve existing verification and source state. A fresh search candidate is identified by the SerpApi channel, no verification and Unknown or legacy Active status. Its age uses LastSeenAt, the latest observation, without a separate search history. LastUpdatedAt concerns content, DetailEnrichedAt concerns detail retrieval and SourcePublishedAt concerns posting. None substitutes for LastVerifiedAt.
- A disabled source, omitted page, exhausted budget, parser failure, cancellation, ambiguous removal, block, timeout or failed write supplies no negative evidence. Completed independent listing transactions can survive partial or failed runs. Shared job IDs do not transfer evidence between sites.

## Effective state

Use JobLifecycle.Evaluate(listing, sourceCode, now) for every linked listing with one UTC instant and the configured evaluator. Pass the results to JobLifecycle.Rollup. Reads must include disabled sources. Time alone changes the result. No expiration writer or automatic deletion is required.

| Evidence | Effective result |
|---|---|
| Verified Closed or Expired | Preserve the terminal reason until a newer verification |
| Deadline at or before now | Expired unless already confirmed Closed |
| Verified Active younger than DirectDays | Active |
| Unverified search lead younger than SearchDays | Candidate |
| Either positive window reached or passed | Stale unless terminal evidence applies |
| Other evidence, including unsupported legacy terminal labels | Unknown |

Active wins globally, followed by Candidate, Stale and Unknown. With only terminal results, all Closed yields Closed and any Expired yields Expired. Empty sets yield Unknown. Reasons remain available per listing. Job.Status caches Active, Closed or Expired on recalculation and maps other results to Unknown. Existing rows can retain historical cached values. Future browsing and matching must evaluate evidence at read time and must never filter solely on Job.Status. Candidate is unverified and age alone never confirms expiry.

## Configuration and storage

Discovery:Lifecycle:DirectDays defaults to 7 and Discovery:Lifecycle:SearchDays to 3. Override either independently with Discovery:Lifecycle:Sources:<code>:DirectDays or SearchDays, for example Discovery__Lifecycle__Sources__ricebowl__DirectDays=5. Codes refer to the listing source. Options bind at startup and require positive integers. Windows are elapsed 24-hour days, exclusive at the upper bound.

Apply AddListingLifecycleEvidence explicitly through the existing provider workflow before deploying the backend. Both new JobSourceListings columns (LastVerifiedAt and SourceExpiresAt) are nullable. SQLite stores UTC ticks and PostgreSQL stores timestamp with time zone. No index, backfill, ID change or historical rewrite. A migration cannot reconstruct past authority. Startup does not migrate.

## Verification scope

LifecycleTests exercises controlled instants, legacy SQLite upgrade, offset round trips, deadlines, freshness overrides and identity-preserving reopening. DirectSourceRunTests and GoogleJobsPersistenceTests cover offline fixture ingestion, blocked or disabled scans, partial writes and weak rediscovery. SQLite tests use disposable databases. Provider SQL and snapshot checks do not establish PostgreSQL runtime behavior. Offline fixtures cannot confirm current source semantics.

## Closeout

RawJobListing.Verification is excluded by JsonIgnore from the System.Text.Json payload used by PersistListingAsync. The ordinary SourceStatus string remains in that payload. Reverification alone advances LastVerifiedAt without changing ContentHash or LastUpdatedAt. A title edit changes both content indicators. No hash format transition, rewrite or migration is needed.

LifecycleTests also covers conflicting equal timestamps, mismatched candidate identity, explicit false without a deadline, retention of a future deadline and an empty rollup. Candidate freshness still uses shared LastSeenAt. PostgreSQL concurrent persistence and Google Jobs transaction completeness need separate review. Permanent closure signals and date-only expiry conventions remain unverified.
