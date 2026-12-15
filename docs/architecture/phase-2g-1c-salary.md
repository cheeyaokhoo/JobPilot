# Phase 2G.1C — salary evidence and atomic selection

Status **implemented** with approved durable evidence storage. The owner accepted the Phase 2G.1B cross-site reuse deferral. Phase 2G.1 remains open.

## Pipeline audit

Line references for removed statements refer to the incoming working tree (master 0ea1cd4 plus uncommitted work).

| Question | Evidence and finding |
|---|---|
| Entry points | Hiredly detail template lines 43–47 reads JSON-LD and NEXT salary wording. The sister detail template lines 29–35 reads JSON-LD. SerpApiGoogleJobsAdapter.cs:202 reads detected salary. TemplateDrivenJobDetailExtractor.cs:40 reads enrichment wording. Generic adapters supply RawJobListing.SalaryText. |
| Structured → display | DirectSources/ExtractedJobMapper.cs:39 previously preferred BuildSalaryText, which rendered the available endpoint as a single amount. Hiredly kaiice publishes “2500 - 3500” plus structured MYR/month data. Watsons publishes min 12, max 24, unit MONTH on both sites. |
| Display → numbers | JobListingNormalizer.cs:99–122 previously took two numbers, repeated a singleton and interpreted a bare dollar sign as USD. It could mistake unrelated amounts for a range. |
| Original wording | JobSourceListing.cs:32 has one OriginalSalaryText. Direct writes at JobDiscoveryRepository.cs:169,186 persisted display text. Google writes at JobDiscoveryRepository.GoogleJobs.cs:247,275 and enrichment at JobStreetEnrichmentStore.cs:60 shared the same slot. Existing rows cannot identify reconstruction versus verbatim text. |
| Missing bounds | Job.cs:16–19 allows nullable endpoints, but the old parser lost direction. The new structured and directional text paths retain it. |
| Defaults | No job-source contract justifies filling currency or period. The Search Profile preference defaults are unrelated. |
| Mixed tuples | Generic/direct ApplyNormalized at JobDiscoveryRepository.cs:274–277 independently coalesced bounds, period and currency. Google lines 342–345 and enrichment lines 91–94 filled gaps independently. |
| Search precedence | Google could fill missing pieces of an existing stronger tuple, and direct writes could retain snippet fields. Neither strategy established whole-record priority. |
| Provenance | The channel describes discovery, not necessarily salary origin. DetailEnrichedAt includes attempts. Neither establishes whose salary won. |
| History | Existing cache values, timestamps and hashes cannot recover lost endpoints, units, origin or wording. Never use them as a backfill. |

## Evidence and normalization

RawJobListing keeps the previous SalaryText display for hash compatibility. New JSON-ignored fields carry verbatim extracted wording and structured strings separately. OriginalSalary selects actual wording only. A reconstructed display is never written to OriginalSalaryText. Only actual wording fitting the existing 500-character column is stored. A structured-only update cannot replace older wording with a reconstruction. Both inputs persist in the versioned JSON column, including wording longer than 500 characters. Display-only changes retain prior hash semantics.

JobListingNormalizer.ParseSalary is the sole numeric normalization entry point. Structured endpoints stay independent. A schema.org point value supplies both bounds only if neither endpoint exists. A range takes priority over a redundant point. A bare textual amount is fixed. From, minimum, plus and up-to forms retain a null bound. K means thousands, M is ambiguous. Supported currencies are RM/MYR, USD and SGD. A dollar sign alone establishes no currency. Supported units are hourly, monthly and annual. No conversions. Unknown formats are withheld from comparison. Structured/text disagreements are compared within one record, never filled from another record.

The pure SalaryEvidence evaluator returns typed reasons. In precedence order, absence is NotDisclosed, mixed currencies, inconsistent units or structured/text contradictions are Conflicting, unresolved reliable disagreement is globally Conflicting, unparseable wording is Unknown, and invalid amounts/ranges, missing units/currency, unsupported currency, multiple unrelated numbers, supplements and incomplete legacy evidence are Suspicious. Otherwise evidence is Reliable. An optional evaluator argument can flag low monthly MYR amounts. Production passes no threshold. A proposed review cutoff below MYR 100 per month separates the 12–24 fixture from 1,700–2,000 and 2,500–3,500 examples. This is a sample-based review suggestion only, subject to approval. There is no statutory check.

## Selection and writes

SalaryWriter.ApplyAsync is shared by JobDiscoveryRepository.cs:193 (generic, direct, deduplication, reopening), JobDiscoveryRepository.GoogleJobs.cs:288 and JobStreetEnrichmentStore.cs:93. Missing input preserves prior observations. The writer combines incoming listings with stored siblings and recomputes the cache even when the incoming salary is absent. Evidence and the four salary fields are saved together. A new observation supersedes its own slot. Current means no passed deadline or confirmed terminal status. Lifecycle is read only. Verification time is never salary evidence.

SalarySelection.Select ranks Reliable, Suspicious, Unknown and NotDisclosed, excluding contradictory evidence from numeric use. Within quality, detail beats snippet, then current beats terminal. Ordinal source code and external ID (fallback canonical or original URL) break equivalent ties. All reliable pairs are checked for differing currency/period or disjoint inclusive intervals. Null endpoints are open. If the best authority/current group contains a material conflict, no winner exists. A superior group can resolve the choice while retaining CrossSourceConflict. Only a Reliable winner writes numbers. All four cached fields are assigned together, including nulls. Otherwise all four are cleared on reselection. This is tuple atomicity, not a redesign of the wider Google transaction.

## Examples and storage matrix

The tuple order is minimum, maximum, currency, period. “Empty” means four nulls on a new job or an unresolved selection. Historical outcomes below are code-based examples, never observations of live data.

| Evidence | Previous behavior | New global tuple and quality |
|---|---|---|
| Saved Hiredly kaiice monthly | Reconstructed wording persisted | 2500, 3500, MYR, Monthly · Reliable, actual wording retained |
| Synthetic RM 15 hourly | Fixed hourly | 15, 15, MYR, Hourly · Reliable |
| Synthetic USD 50000 annually | Fixed annual | 50000, 50000, USD, Annual · Reliable |
| Synthetic from RM 15 hourly | Repeated 15 | 15, null, MYR, Hourly · Reliable |
| Synthetic up to RM 4000 monthly | Repeated 4000 | null, 4000, MYR, Monthly · Reliable |
| Synthetic absent / negotiable | Nulls without distinction | Empty · NotDisclosed / Unknown |
| Synthetic structured 15 MONTH vs RM 15 hourly | Display masked disagreement | Empty · Conflicting |
| Saved sister Watsons 12–24 MONTH | Monthly | 12, 24, MYR, Monthly · Reliable by default, Suspicious with proposed review enabled |
| Synthetic RM 15 without a period | Partial numbers | Empty · Suspicious |
| Synthetic equally strong USD vs MYR or hourly vs monthly | Could retain a mixture | Empty · Conflicting, not comparable |
| Synthetic 3000–5000 monthly snippet then direct hourly minimum 15 | Independent coalescing could retain 5000 if given a null max | 15, null, MYR, Hourly · Reliable with CrossSourceConflict |

## Durable evidence and provider migrations

JobSourceListings.SalaryEvidenceJson is nullable TEXT on SQLite and text on PostgreSQL. Apply AddSalaryEvidence explicitly after AddListingLifecycleEvidence, before starting the updated backend. SQLite migration 20261214105828 and PostgreSQL migration 20261214105838 each add one column without defaults, backfill or indexes. Rolling back drops this column and its evidence.

Version 1 stores Detail (direct or enrichment) and Search (google_jobs or generic) separately. Each observation carries Origin, SourceKey, PublishedText and Structured (Min, Max, Currency, Unit, Fixed). Raw tokens remain strings, including invalid tokens. A new nonempty observation replaces only its own slot. Missing salary does not delete either slot. There is no history table. An unsupported version or malformed document fails the operation instead of silently replacing evidence.

Call ListingSalaryEvidence.Select with all listings for one job and one UTC instant. It re-parses the observations and returns the deterministic selection, source listing ID and winning candidate with origin and raw inputs when available. Reasons and winner metadata are derived on demand. Existing null documents use legacy text only as LegacyEvidenceIncomplete. No original wording, authority or numeric winner is inferred from the cached Job. Previously lost data requires a real source refresh.

Disposable SQLite coverage includes migration from the lifecycle schema, legacy text preservation, cross-context order reversal, material conflicts, independent search and detail evidence, long wording, invalid raw structured tokens and empty refreshes. Both snapshots and PostgreSQL SQL generation were verified. PostgreSQL application and concurrent writes remain unverified.

## Consumer contract and verification

Phase 3 and Phase 5 should consume SalarySelection (quality, typed reasons, period, currency, nullable bounds and winning listing ID when known). Resolve the listing to its source. A cache alone is insufficient. Compare only Reliable evidence with identical currency and period. Unknown endpoints remain open, never zero. Jobs without a comparable salary remain eligible for browsing and recommendation. No scoring, filtering API or conversion is included. Future SQL filtering needs a verified projection or application evaluation before pagination. Existing Job columns alone cannot implement reliable-only filtering.

DiscoveryMappingTests exercises quality, precedence, compatibility and selection. DirectSourceTemplateTests and DirectSourceRunTests check saved fixtures and the absence of fabricated original wording. GlobalDiscoveryTests covers SQLite transitions, identity-preserving reopening, generic deduplication, order and conflicts. GoogleJobsPersistenceTests exercises both arrival orders and a second context. DeepSeekEnrichmentTests checks replacement of an incompatible prior tuple without calling a provider. No live provider or production data was sampled.
