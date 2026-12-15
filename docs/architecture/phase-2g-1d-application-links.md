# Phase 2G.1D — Application link governance

## Evidence and storage

A global Job has no application URL. JobSource.BaseUrl identifies a source. Generic and direct discovery pass RawJobListing.Url into JobSourceListing.OriginalUrl. CanonicalUrl supports source-scoped identity alongside ExternalJobId. The shared Ricebowl and MauKerja identifier can join jobs while their localized listings remain separate. JobStreet enrichment uses the existing identity URL for detail retrieval and supplies no separate navigation evidence.

Google Jobs is a channel. The adapter reads apply_options with source_link as fallback. Neither share_link nor via proves a destination. Previously the adapter and repository both normalized URLs. Indeed normalization reduces /rc/clk to /viewjob with jk alone. Canonicalization can discard ref, source and fragments. Later search observations could replace directly verified URLs. There was no actionable selection policy.

The adapter now carries ObservedUrl beside normalized Url. Persistence maps the observed host, retains the original navigation string including routing and tracking parameters, and keeps normalized identity for deduplication and Google content hashes. Google observations longer than the 2,000-character URL field are skipped without truncation. Weak updates protect verified or enriched records, HTTPS, existing queries and host identity. A newer direct verification may replace the source URL. Selection never synthesizes a URL from a canonical key. Old stripped parameters cannot be recovered offline.

## Durable destination evidence

Apply AddApplicationUrls explicitly after AddSalaryEvidence and before starting the new backend. SQLite migration 20261214124353 adds nullable TEXT. PostgreSQL migration 20261214124358 adds nullable text. Both add only JobSourceListings.ApplicationUrlsJson. No defaults, indexes, backfill or startup migration. Downgrade drops the column and loses its contents.

Version 1 uses System.Text.Json. This illustrative observation uses a Workday route from hiredly-list-page2.html and a synthetic observation time.

```json
{
  "Version": 1,
  "Destinations": [
    {
      "Url": "https://bpinternational.wd3.myworkdayjobs.com/bpCareers/job/Malaysia---Kuala-Lumpur/Reporting-and-Data-SME_RQ118810",
      "Origin": "SourceCard",
      "ObservedAt": "2026-12-14T10:00:00+00:00",
      "Channel": "direct"
    }
  ]
}
```

The containing listing supplies JobSourceId, listing ID and job relationship. Channel derives from Origin, so a later change to listing discovery metadata cannot relabel a stored direct observation. ObservedAt records ingestion time. It says nothing about a destination being independently fetched. No eligibility flag is stored.

- Hiredly reads externalJobUrl from explicit card and detail fields. Recent-detail skips can still retain a card destination. Source identity remains the original Hiredly page. Generic persistence accepts explicit detail and card fields excluded from the content hash. Description hyperlinks are ignored. Ricebowl, MauKerja and current JobStreet enrichment have no separately supported external field.
- Google options retain the exact navigation text before grouping by source plus external ID or canonical URL. Each group contributes one listing and its alternative routes. GoogleSource identifies the source_link fallback. Both Google origins use serpapi_google_jobs. Exclusions still apply before Google persistence.
- Full ordinal URL text including query and fragment defines duplicates. Rank Detail, SourceCard, GoogleOption, GoogleSource in that order. Within each origin prefer HTTPS, newest observation, then ordinal URL. Keep the strongest observation for each exact URL and retain the first Discovery:ApplicationLinks:MaxDestinations items, default 10, clamped to 1–50. The saved Google sample has at most eight options per result. The source URL remains separate from this JSON budget.
- Skip URLs over 2,000 characters without truncation. Reject embedded credentials and common sensitive query or fragment fields such as API keys, tokens and passwords. Only explicit destination fields enter the evidence, never HTML or full responses. Diagnostics emit counts only.
- No current adapter signals confirmed replacement. Omission, partial extraction or a failed request cannot revoke evidence. New distinct routes coexist until bounded eviction. The merge uses current listing state across contexts and runs. Concurrent writers still require coordination under the existing single-instance deployment model.
- Null, empty, malformed and unsupported versions yield no retained candidates. Unknown properties are ignored. Unsupported origins, invalid observations and duplicates are skipped. A later valid write emits the supported version. Historical rows stay null until explicit ingestion. The selector also evaluates OriginalUrl if absent from the retained set, through the same checks. No reconstruction of lost routes.

## Offline policy

ApplicationLinks uses .NET absolute HTTP(S) URI validation, default ports, DNS names, IDN ASCII normalization, case folding and trailing-dot normalization. Credentials, controls, backslashes, localhost, single labels, local names and all literal IPs are rejected. Only HTTPS is actionable. Existing Discovery:GoogleJobs:ExcludedApplicationDomains rules apply before positive recognition, including exact domains, dot-boundary subdomains and the glassdoor.* label rule. New excluded Google options remain filtered. Historical excluded rows stay stored.

| Category | Evidence |
| --- | --- |
| EmployerCareer | Explicit trusted job ID, exact host and scoped career path. No production employer ownership evidence currently supplied. |
| RecognizedAts | Hiredly fixture Workday tenants bpinternational.wd3.myworkdayjobs.com with bpCareers/job and RQ IDs, maxine.wd3.myworkdayjobs.com with en-US/Maxis-Career/job and JR IDs. No ownership claim. |
| RecognizedJobPlatform | Numeric job routes on my.jobstreet.com, malaysia.indeed.com viewjob or rc/clk with jk, my.hiredly.com jobs slugs, www.ricebowl.my and www.maukerja.my job routes with shared ten-character IDs. |
| Aggregator | Configured exclusion, never eligible. |
| Unknown | No trusted match, including unsupported ATS routes and employer-like names. |
| Invalid | Missing or structurally prohibited. |

The selector requires listing, job and source attribution. JobLifecycle evaluates each listing independently at the supplied instant. Verified Active ranks before fresh unverified Candidate. Stale, Unknown, Expired and Closed are ineligible regardless of sibling state. Within each tier prefer trusted employer, then ATS, then platform. Break ties by newest destination observation (verification or candidate observation for the original URL fallback), ordinal source code, ordinal original URL and listing ID. Rejected options carry reasons with no URL. No eligible option yields null, including an empty set. No lifecycle or salary writes occur.

## Diagnostics and consumption

The existing --aggregator-report reads untracked records and emits counts only. OnlyExcluded and OnlyUnknown require nonempty homogeneous sets. WithInvalid can overlap eligible jobs. BlockedByLifecycle means no selection and at least one otherwise suitable route blocked by lifecycle. Jobs without listings count toward totals. No live database report was run.

Future browsing may show a vacancy without Apply. Actionable recommendations should require a selection and label Candidate evidence unverified. Structural classification does not establish live URL reachability or guarantee destination safety. Future outbound checks require separate SSRF and redirect review. Tests cover fresh SQLite and upgrade from AddSalaryEvidence with preserved IDs, relationships, salary and verification fields. A saved Hiredly card supplies the Workday URL in a controlled incremental touch. A modified detail fixture tests an explicit nonempty external field. Synthetic Google options exercise repeated runs and reversed processing across reopened contexts. PostgreSQL verification covers generated SQL and model snapshots only. PostgreSQL runtime, redirects, DNS, external services and frontend are outside verification.
