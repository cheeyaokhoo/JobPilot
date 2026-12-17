# Phase 7B company intelligence • implementation and acceptance

17 December 2026 • master at 7b31b07 plus unstaged changes

**Offline backend PASS. Overall PARTIAL.** Frontend contract handoff is ready for a migrated disposable environment. Live provider compatibility, development upgrade and production operation remain unverified.

## Scope and implementation

- Reused the [local probe](phase-7-deepseek-company-research-probe.md), Python transport definitions and sanitized cost evidence. Native tools failed JSON compatibility and spend control. Controlled Search and Fetch plus deepseek-flash JSON mode returned traceable reports, with two truncations at 3,000 tokens and successful separately authorized 6,000-token reruns. No probe code or raw payloads are production dependencies.
- [Architecture and limits](../architecture/phase-7-company-intelligence.md) describe the four core tables and JobCompanies extension. Exact trimmed Malaysian legal-form labels can share a company. All other employer strings stay provisional per job. This intentionally fragments ambiguous names. No external verification is inferred. Related jobs and existing Explorer, recommendation and My Jobs summaries use the shared projection. No score, commute, lifecycle, personal-state or application rule changes.
- [Frontend handoff](../api/phase-7-company-intelligence-contract.md) covers GET company, GET jobs, POST research/runs, GET individual run and POST cancel under /api/v1/companies/{companyId}. Runtime OpenAPI exposes all five and cookie security plus mutation CSRF headers. No public company search, arbitrary creation or automatic paid execution.
- Single-instance execution allows two investigations globally and one per company. Seven-day shared cache including limited results, three-day failure cooldown, owner cancellation, restart recovery and transactional publication. A failed refresh leaves the old report and sources readable. Run progress shows attempted units. No shared initiator identity.
- Five single-query searches with eight results each, five single-URL fetches, one analysis, zero retries. 512 KiB per response, five 1,200-character excerpts, 16,000 serialized analysis bytes, estimated 17,000 input tokens including framing, 6,000 output tokens, 45 seconds per call and 180 seconds overall. Peak estimate **US$0.0198** before tax using probe prices. No provider-side hard input token guarantee. Usage is an operational estimate.
- No real source was approved. Exact page permission and identity binding are mandatory. Restricted review platforms and LinkedIn are excluded. News, filings and official websites remain unconfirmed. Employee and candidate feedback coverage is unavailable. Search visibility grants no storage or analysis rights. Synthetic tests exercise approved sources only. Exact quote and source checks, opinion separation and conservative classification reduce unsupported output but cannot establish semantic truth or independently verify hidden redirects. Provider errors, malformed reports and truncation cannot publish limited results.

## Verification

| Check | Result |
|---|---|
| Baseline backend | PASS 602 passed, 0 failed, 0 skipped |
| Solution build, no restore | PASS 0 warnings, 0 errors |
| Complete backend suite, no build | PASS 615 passed, 0 failed, 0 skipped |
| Focused provider suite | PASS 11 cases including timeout, size, invalid envelopes and truncation |
| Disposable fresh SQLite and Phase 6 upgrade | PASS 20261216160835_AddCompanyIntelligence |
| EF model comparison | PASS SQLite and PostgreSQL, no changes pending |
| PostgreSQL upgrade SQL | PASS 20261216160839_AddCompanyIntelligence, five tables, both backfill statements and migration history generated |
| PostgreSQL runtime | NOT RUN |
| Transitive NuGet audit | PASS no vulnerable packages reported across seven projects |
| Whitespace | PASS Git diff check and new-file inspection |
| React build and suite | NOT RUN backend only, previous 397 remains historical |
| Actual development upgrade and live research | NOT RUN |

The disposable upgrade started at 20261215182245_AddCommuteIntelligence. Six synthetic jobs yielded six links and five companies. Original IDs, names and a workplace association survived. Integrity returned ok and foreign-key check returned no rows. Concurrent writes converged on one new company. Unfinished-run uniqueness, restart handling and a forced insert failure after deleting the old report demonstrated rollback. Existing discovery and matching preservation tests also passed. These results do not certify a real data upgrade. EF CLI 10.0.12 warned about runtime 10.0.16. No tools were upgraded.

A cancellation race initially produced HTTP 500. Admission, finalization and cancellation now share a gate and cancellation persists before signalling. The truncation fixture needed a longer page to reach analysis after fragment-only retention. Both regressions passed in the final run.

## Proposed live authorization • blocked

Candidate from the probe inventory is **Social Multiway Sdn Bhd**. Confirm a current matching job first. The probe found no verified official site. No URL is eligible today. Obtain and record rights for one exact independently confirmed public page covering search discovery, retrieval, excerpt retention, model processing and navigation. Verify public hosting, provider redirect safeguards, current unit prices and billing semantics. Stop if any requirement is unresolved.

Only after separate approval, use the C# service in a disposable migrated environment with one registered page, one company, one Search request (one query, up to eight results), one Fetch request (one URL), one JSON analysis at most. Budget up to 17,000 estimated input tokens, 6,000 output tokens and **US$0.0138** before tax at the same peak rates. Zero retries, 45 seconds each and 180 seconds overall. Stop on a cap, timeout, error, unsafe destination, invalid response or ambiguous source. No substitute company or second attempt. Expect a correlated v1 report with exact quotes and permitted links or a seven-day limited report if no evidence qualifies. An empty result does not verify the unused Fetch or analysis paths. Check usage, status, shared read and cached repeat without additional calls.

No paid calls were made. No actual database upgrade, credentials, existing feature switches, React files, pre-existing probe artifacts or Git history were changed. Before running this code against the development catalogue, obtain separate migration approval. Production remains blocked pending permissions, runtime validation and deployment checks.
