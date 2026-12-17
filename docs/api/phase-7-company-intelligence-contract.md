# Company intelligence • Phase 7B

All routes under /api/v1/companies/{companyId} use the authenticated Identity cookie. POST has no body and requires X-XSRF-TOKEN. IDs are UUIDs.

- GET returns CompanyView including the current shared report and latest run.
- GET /jobs?page=1&pageSize=20 returns JobPage with Explorer defaults.
- POST /research/runs returns 202 for admission, 200 for cached or already running.
- GET /research/runs/{runId} returns RunView.
- POST /research/runs/{runId}/cancel returns RunView for the initiating user only.

JobItem adds nullable companyId and companyReportAt. No GET initiates research.

## Phase 7D additions

CompanyView.name is the recorded employer label. identityStatus is Associated for deterministic grouping or Unresolved for a job-scoped identity. Neither means independently verified. No independent identity, industry, country, website or registered-name field is currently supported. No migration of report JSON is needed.

unavailableReason is null when enabled. Otherwise ServiceDisabled covers disabled service or missing/invalid credential, IdentityUnconfirmed covers provisional or unsuitable identity, and NoPermittedSources covers an eligible label without approved pages. Configuration takes precedence. Cache age, capacity and cooldown remain separate. Older responses without either field use neutral fallbacks.

## Client flow

Admin and User use credentials included. Obtain a fresh token after login from GET /api/v1/security/csrf-token. Treat all times as UTC, including SQLite timestamps without a suffix. Responses are private, no-store. Render report fields as text, never markup. Navigate only via sources[].url. No owner parameter or force option.

Example GET /api/v1/companies/11111111-1111-1111-1111-111111111111 after a synthetic limited investigation

```json
{
  "id":"11111111-1111-1111-1111-111111111111",
  "name":"Demo Bhd",
  "status":"LimitedInformation",
  "publishedAt":"2026-12-17T01:00:00Z",
  "expiresAt":"2026-12-24T01:00:00Z",
  "retryAt":null,
  "report":{"version":1,"company":"Demo Bhd","claims":[],"limitations":["Insufficient permitted evidence, including employee feedback."]},
  "sources":[],
  "latestRun":{
    "id":"22222222-2222-2222-2222-222222222222",
    "state":"Completed","startedAt":"2026-12-17T00:59:59Z","finishedAt":"2026-12-17T01:00:00Z",
    "failure":null,"canCancel":false,"searches":1,"fetches":0,"analyses":0
  },
  "enabled":false
}
```

CompanyView.status is NotResearched, Researching, Available, LimitedInformation, Stale or Failed. A report remains visible during a refresh and after failure. When a report exists its status takes precedence. Check latestRun independently. With no report, report, publishedAt and expiresAt are null and sources is empty. Before the first attempt latestRun is null. A stale empty report is still limited. Do not interpret missing reviews as negative. enabled requires an active switch, credential, eligible identity and approved sources. It does not override expiry, capacity or retryAt.

Example POST /api/v1/companies/11111111-1111-1111-1111-111111111111/research/runs with X-XSRF-TOKEN and empty body returns 202 with Location and RunView

```json
{"id":"22222222-2222-2222-2222-222222222222","state":"Running","startedAt":"2026-12-17T00:59:59Z","finishedAt":null,"failure":null,"canCancel":true,"searches":0,"fetches":0,"analyses":0}
```

Poll the run GET only while Running. Counts indicate reserved attempts, never percentage. Terminal states are Completed, Failed and Cancelled. Reload CompanyView after completion. A 200 start returns the existing latest RunView for a fresh seven-day cache or an active run. Only show cancel when canCancel is true. Cancellation is POST with an empty body and returns 200. Only the initiator can cancel, including for Admin. No user identifiers are returned.

Failure is null or Interrupted, Timeout, ProviderFailure or InvalidResponse. Failed investigations are blocked for three days. Show the prior report with a stale indicator and check retryAt. No automatic retry.

## Evidence and display

Report has version 1, company, claims and limitations. A claim and corresponding synthetic source might look like

```json
{
  "claim":{"topic":"Technology","kind":"ReportedClaim","text":"Demo Bhd makes equipment","evidenceId":"E1","quote":"Demo Bhd makes equipment"},
  "source":{"id":"E1","url":"https://company.example/","title":"Overview","category":"Official","method":"Search","observedAt":"2026-12-17T00:59:59Z","date":null,"text":"Demo Bhd makes equipment"}
}
```

Join evidenceId to id within the same publication only. date is an optional publication date. Methods are Search or Fetch. Categories are Official, Filing, News, Employee or Candidate. Display attribution and limitations. Claim kinds are VerifiedFact, ReportedClaim, EmployeeOpinion, CandidateOpinion and AIInterpretation. Topics are Overview, EmployeeExperience, PositiveFeedback, Concerns, Management, Benefits, WorkLife, Development, Security, Interview, Technology, News and Workplace. No company score.

## Jobs and errors

GET /jobs accepts positive page and pageSize (maximum size 100). Uses Active and Candidate, latest first, excludes ignored jobs for the current viewer. Same [Explorer](phase-3-job-explorer-contract.md) items and pagination (page, pageSize, totalItems, totalPages, hasNextPage, hasPreviousPage). All shared JobItem consumers including recommendations and My Jobs receive companyId (UUID or null) and companyReportAt (UTC timestamp or null). Hide navigation if unlinked.

- 400 invalid query or missing/invalid anti-forgery token. 401 unauthenticated. 404 nonexistent or unlinked company, mismatched run or unauthorized cancellation. Allow an empty error body.
- 409 problem title ResearchDisabled or Inactive. 429 Cooldown or Capacity. For example `{"title":"Cooldown","status":429}` with possible additional Problem Details fields. Check CompanyView for retryAt. Operational provider errors appear on the run, independently of initial admission.
