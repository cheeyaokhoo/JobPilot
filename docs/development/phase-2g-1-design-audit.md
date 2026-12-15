# Phase 2G.0 verification and 2G.1 design audit

14 December 2026 · master at 0ea1cd4, initially clean. The status record cites its parent d9737db. The intervening commit updates documentation and probe tracking. Only the package fix is implemented. Sections A–D and the scheduler checks below are proposals.

## Security evidence

Ran dotnet restore JobPilot.slnx --force-evaluate -p:NuGetAuditMode=all, dotnet build JobPilot.slnx --no-restore, dotnet test backend/JobPilot.Tests --no-build and dotnet package list --project JobPilot.slnx --vulnerable --include-transitive --no-restore before and after the change.

| Check | Before | After |
|---|---|---|
| Restore and build | Passed, 11 NuGet warnings across projects, zero compiler warnings or errors | Passed, zero warnings or errors |
| Backend passed / failed / skipped | 194 / 0 / 0 | 194 / 0 / 0 |
| Direct and transitive audit | Two affected packages at 10.0.15 | No findings across seven projects with configured feeds |

- NU1902, moderate [CVE-2026-136581](https://github.com/advisories/GHSA-47j5-f64q-w7xc), affects Microsoft.AspNetCore.Identity.EntityFrameworkCore and Microsoft.Extensions.Identity.Core from 10.0.0 inclusive to 10.0.16 exclusive.
- NU1903, high [CVE-2026-133289](https://github.com/advisories/GHSA-fq9x-gv3c-8fxr), affects Microsoft.Extensions.Identity.Core 10.0.0 through 10.0.15.

Infrastructure directly references Identity.EntityFrameworkCore. Updating that reference to the first fixed release 10.0.16 brought Identity.Stores, Identity.Core and EF Core Relational to 10.0.16 transitively. The SQLite provider remains 10.0.15. No extra pins, provider upgrades or model changes were necessary for these advisories. SDK 11.0.101 built net10.0 with both .NET and ASP.NET Core 10.0.16 installed. No local installation required. Older 10.0.5 runtimes remain installed. Verify deployment hosts and republish self-contained distributions with patched runtimes separately.

Frontend scripts initially lacked vitest and tsc. In an isolated copy, npm ci --no-audit --no-fund using the existing v3 lockfile, npm test (128 passed across eight files) and npm run build succeeded. Node 24.8.0 is below the supported 24.15.0 minimum on the 24.x line for jsdom and w3c-xmlserializer. PostgreSQL runtime, live links, provider calls and sustained scheduling were outside this verification.

## A. Listing evidence and global availability

| Existing storage | Actual meaning and limits |
|---|---|
| Job.FirstDiscoveredAt, LastSeenAt, Status | Shared first and latest observation and stored rollup. No private user state. |
| JobSourceListing.FirstSeenAt, LastSeenAt, SourcePublishedAt, SourcePostedText | Source observations and publication evidence. TouchRecentlySeenAsync advances listing and job sightings even when detail is skipped. |
| LastUpdatedAt, ContentHash, DetailContentHash, DetailEnrichedAt | Change and enrichment evidence. Recent direct detail skips use DetailEnrichedAt (three days). Enrichment can come through another channel. None universally proves availability. |
| SourceStatus, DiscoveryChannel, DiscoveryChannelJobId | Source state and channel identity. The channel job ID does not identify a run. |
| JobSource.IsEnabled, DiscoveryRun.JobSourceId | Collection switch and source-level history including time, outcome, request, incremental skip, exclusion and error counters. No listing-to-run FK or inventory completeness guarantee. |

ExtractedJobMapper already maps expired=true or a past validThrough to Expired and otherwise emits Active. The expiry instant is lost. Google Jobs persistence assigns Active from a returned link. JobDiscoveryRepository.RecalculateJobStatusAsync currently gives any Active priority, all Closed → Closed, all Expired/Unavailable → Expired and other mixtures → Unknown. Unavailable alone is insufficient proof. No age-based evaluation exists.

**Proposed evidence order.** Keep SourceStatus for explicit results. Add nullable SourceExpiresAt and LastVerifiedAt only on listings to retain the deadline and time of a successful authoritative detail check (including explicit closure). Preserve the last confirmed state across weak sightings. A newer verified reopening clears obsolete expiry and recomputes the job. A Google result or sitemap hit must never reverse confirmed closure. Require a trusted source field, explicit closed page or documented permanent removal semantics. Treat ambiguous 404s as unknown pending recheck. Ignore malformed dates, respect explicit offsets and interpret date-only expiry through the end of the source-local day when documented. Contradictory evidence triggers review. Do not infer deadline from publication. Defer a nullable LastSeenRunId unless tracing individual sightings is required. A single FK cannot reconstruct history.

**Proposed policy for approval.** Derive stale at read time using an injected clock and source-specific freshness window. Start evaluation with 7 days since positive verification for direct sources and 3 days since last sighting for unverified search leads, which remain labelled unverified. Compare with 14 and 7 days respectively on fixture replays. Longer windows retain coverage at the cost of dead leads. A list touch cannot extend verified freshness. No age alone confirms expiry. Hiredly covers three recent pages and the two sister sites currently read one child each. Even a successful run is partial. Absence, disabled sources, failed or truncated scans, blocks, 403, 429 and timeouts never change confirmation. Age can still advance independently.

| Evidence across listings | Effective job and consumer behavior |
|---|---|
| Fresh active plus expired or stale | Active. Prefer the fresh usable listing. |
| All confirmed expired | Expired. All closed gives Closed. Mixed confirmed terminal states give Expired with individual reasons retained. |
| New authoritative active after expiry | Active again on the original IDs. |
| No fresh active, some unresolved | Stale if previously positive and aged, otherwise Unknown. Offer opt-in browse, omit from automatic matching. |
| Disabled, failed or partial source | Preserve evidence and apply ordinary clock rules only. |
| Active with only unsuitable links | Active but non-actionable under D. |

Reuse the existing rollup in a shared pure evaluation used on writes and future reads so time alone can change effective results without a worker. Never filter solely on cached Job.Status. Future paired migrations should initialize new fields to null, retain original history and treat legacy Unavailable or unsupported terminal states as uncertain until verified. No fabricated timestamps, automatic deletion or startup migrations. Test all table rows, exact deadline boundaries, weak rediscovery after closure and migration of legacy rows on both providers.

## B. Ricebowl and MauKerja efficiency

DirectSourceDiscoveryService coordinates TemplateDirectSourceAdapter, HiredlyAdapter and two RicebowlMauKerjaAdapter instances. SitemapParser reads entries. PoliteHttpFetcher enforces session limits. Both sister sites use ricebowl-maukerja.detail.v1. The configured ID is **ten case-sensitive alphanumeric characters**, e.g. 80ZIiYzgRF in fixtures. Numeric coercion would lose valid identities. SharedIdentitySources and FindSharedIdentityJobAsync already link sister IDs with legacy slug support. Within a source, external ID then canonical URL identify the listing. Exact normalized title/company/location with a unique cross-source candidate is a weaker fallback. Never merge conflicting strong IDs based on titles.

1. Select up to two distinct matching children per enabled site. Current Take follows index order. Prefer trustworthy lastmod descending, otherwise use tested site numbering (1 then 2). Validate host and pattern. Keep the existing informative-date check, two-day selection window and 2,000 candidate cap across both children. Deduplicate before capping. Record child failures individually. Continue with a good sibling on isolated parse or transient failure, respect host-wide blocks and exhaustion, report partial coverage, and fail if none usable.
2. Deduplicate requests by canonical URL within each site. In one run-all scope share successful common detail results by sister family and exact ID. Never reuse a failure. Manual standalone runs retain the existing recent-detail check. Keep separate candidate lists and per-host budgets. Charge index, children, retries and details against each 150-request cap, including any lower manual override. Do not transfer unused capacity.
3. Upsert one listing per observed source using its own URL, slug, language and attribution, linked to one shared Job. Reuse only validated common fields. Leave unavailable local fields unknown and never copy verification time or closure from a sibling. Fetch separately when localization, changed lastmod, URL, conflicting evidence or a due recheck requires it. Rotate the first detail source on refresh to avoid starving one language. Do not invent a second listing from ID alone.
4. Extend DirectSourceTemplateTests and DirectSourceRunTests with reversed order, overlapping children, one malformed child, changed details, disabled peers and exhausted budgets. For equivalent twins assert one shared detail fetch, two attributed URLs and one job. Replaying should preserve IDs. A changed sibling should refresh independently.

## C. Salary quality

ExtractedJobMapper.BuildSalaryText reconstructs structured values before falling back to text. JobListingNormalizer.ParseSalary extracts up to two numbers, repeats a singleton and recognizes hourly, monthly and annual units. JobSourceListing.OriginalSalaryText retains input to normalization, which can already be reconstructed. Google persistence fills missing values. Direct updates can replace amounts independently of period or currency. Mixing sources can therefore manufacture a salary no source offered.

Preserve verbatim evidence in OriginalSalaryText where available. When structured input cannot be retained losslessly there, propose one nullable listing-level raw evidence field for original bounds, currency and unit. Derive quality and reason from evidence on each parse. Persist a flag only if filtering requires it. Treat Job.SalaryMin/Max/Currency/Period as one tuple selected from a single reliable listing. Prefer recent explicit detail over search snippets. On disagreement retain both inputs and withhold an unresolved tuple from ranking.

Test fixed pay, open-ended bounds (keep missing side null), reversed ranges, mixed currencies, missing units, negotiable text and hourly/monthly/yearly fixtures. Flag monthly figures conflicting with hourly wording or a peer unit, and review unusually low MYR monthly values against a product-approved source-specific distribution. Never silently relabel or extrapolate hours. Show uncertain raw text with a warning. Exclude uncertain or incomparable periods from numeric filters and scoring, with an explicit option to include unknowns. Re-evaluate old evidence offline, leaving irrecoverable units unknown.

## D. Application links

JobSourceUrlMapper validates HTTP(S) and rejects user info. IsExcludedDomain matches configured hosts and subdomains. JobDiscoveryRepository.GoogleJobs filters links, increments DiscoveryRun.ExcludedLinkCount and skips all-excluded results. Program.PrintAggregatorReportAsync (--aggregator-report) counts legacy exposure. The three aggregator-only jobs are a historical observation, not a refreshed database count.

Reuse OriginalUrl and CanonicalUrl. Classify each actual destination independently of DiscoveryChannel. Reject malformed, relative, credential-bearing, local/private literal, non-web and deceptive host variants. Normalize IDNs and trailing dots before exact or dot-boundary matching. Apply exclusions first. Rank verified employer or approved employer ATS above recognized recruitment platforms. Keep aggregators and unknown hosts as attribution only. Prefer fresh active HTTPS links, then latest verification and a stable listing ID. Preserve required application query parameters. A known platform does not prove employer ownership.

Run a read-only offline classification over existing rows, including the reported three. Keep history and recompute on policy changes. Hide the Apply action when no safe candidate exists, label optional browse records and exclude them from actionable matches until a valid link arrives. Extend AggregatorFilterTests and GoogleJobsPersistenceTests for mixed links, lookalike domains, unsupported schemes, historical rows and recovery. No live URL checks.

## Scheduler and integration verification plan

DiscoverySchedulerTests already exercise local ordering, disabled loop, missed slots, cancellation, runner isolation and fresh/stale database guards. Extend these with ISchedulerClock, disposable SQLite, fixture adapters and counting HTTP fakes. Keep external calls off. Use the same assertions later against disposable PostgreSQL.

| Scenario | Controlled check and expected evidence |
|---|---|
| Time and restart | Drive DiscoveryScheduleCalculator and DiscoverySchedulerLoop through 03:59→04:00 and 09:59→10:00 UTC (12:00 and 18:00 Asia/Kuala_Lumpur), midnight and restart before/at/after each slot. Assert one future invocation per slot, no historical replay. Test wake delay exactly ten minutes and just beyond (skip beyond tolerance). |
| Switches | Scheduler off yields no timer work. Exercise per-slot source flags, direct JobSource.IsEnabled, adapter availability and GoogleJobs.Enabled independently. Assert zero outbound calls for skipped sources. Keep MYFutureJobs absent and DeepSeek enrichment off. |
| Manual and overlap | Exercise --discovery-run-all with scheduler off through DiscoveryRunAllService and ScheduledDiscoveryRunner. Pause between CheckBeforeRunAsync and run insertion using two scopes. Confirm a visible Running row blocks a second run, test both sides of 180 minutes and interrupted restart. Exercise --google-jobs-run separately because it calls the channel service directly. A check followed by insert cannot guarantee atomic exclusion across processes. Keep deployment single-instance and record simultaneous admission as a defect. |
| Faults and shutdown | Inject 403, 429, timeout, parse error and failed source. Assert bounded retries, partial counters, later source progress and unchanged prior availability. Cancel while waiting, fetching and persisting. Assert no next source, rollback of incomplete work, final run state or documented stale recovery. |
| Budget and quota | Count requests including retries and manual limits. Extend GoogleJobsAdapterTests for four searches per run, pagination, unavailable quota, missing remaining count and 49/50/51 remaining of 250. IsBelowStopThreshold uses strict less-than, so 50 permits a run. A null quota stops execution but missing counters alone do not trigger this predicate. Decide whether to block at equality, cap each remaining search and fail closed on incomplete metadata before claiming a hard 80% ceiling. |

README's blanket default-off wording needs qualification. The google_jobs seed is disabled but checked-in Discovery.GoogleJobs.Enabled is true and the scheduler master switch is false. Confirm effective controls per entry point before operations. No live configuration or source data was changed.

**Approval sequence.** Agree on authoritative source signals, stale windows and visibility first. Then review shared-field equivalence and refresh priority, salary anomaly criteria, trusted destination lists and quota boundary semantics. Implement each slice independently with fixtures and provider-specific migrations only for approved persisted evidence.
