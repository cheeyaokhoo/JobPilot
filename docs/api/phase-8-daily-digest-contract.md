# Daily Digest • Phase 8C handoff

All paths use /api/v1/daily-digest, authenticated cookie, current principal only and private no-store. Mutations require X-XSRF-TOKEN. GET never schedules work.

- GET /settings and PUT /settings with {"enabled":true} return DigestSettings.
- GET /today returns DigestToday with current state and optional published detail.
- GET /history?page=1&pageSize=20 returns DigestPage in descending Malaysia date order.
- GET /{digestId:guid} returns DigestDetail for the owner only.
- POST /api/v1/commute/runs accepts mode Digest with digestId and optional jobId. Existing single-job preview remains available.

## Homepage and settings

Use the existing authenticated fetch helper with credentials. Admin and User have identical owner isolation. Get a CSRF token from GET /api/v1/security/csrf-token after login. Do not send an owner ID. Responses are private, no-store. Clear pending reads on account changes. The runtime contract is /openapi/v1.json in Development.

GET /today is the initial read. Example before automatic preparation

```json
{"date":"2026-12-17","status":"WaitingForSchedule","nextCheckSeconds":60,"settings":{"enabled":true,"schedulerEnabled":true},"report":null}
```

GET /settings and PUT /settings return the settings object above. PUT accepts exactly one required boolean enabled, for example `{"enabled":true}`. A 200 confirms the preference only. The scheduler must also be enabled by the operator. Requests wake background work during eligible hours. There is no user-facing start, cancel, force or regeneration command.

| Status | Presentation |
|---|---|
| Ready | Show report and default to To Review |
| Empty | Successful published report with zero items |
| Disabled | Offer opt-in |
| Weekend | No weekend edition |
| ProfileRequired | Link to Search Profile to create, correct or enable it |
| SchedulerDisabled | Operator scheduling is off |
| WaitingForSchedule | Optional nullable integer `nextCheckSeconds` advises one read at preparation or after at least 30 seconds during admission. Other states return null |
| Preparing | Preparing or awaiting 08:00 publication. Refresh with bounded GET polling, no percentage |
| Failed | Failed, interrupted or invalidated. A single replacement is possible within the window |
| MissedWindow | No new runs today after 18:00 |

A published edition takes precedence even after disablement. Otherwise the table follows evaluation order. Date means Asia/Kuala_Lumpur, UTC+8. Weekday preparation starts at 07:45, publication at or after 08:00 and new runs stop at 18:00. Only Ready and Empty include report. Stop polling on navigation and logout. Refresh today after preference or profile changes.

## History and items

GET /history uses positive page and pageSize (1–100, defaults 1 and 20). Response items are DigestSummary records, including empty editions, with standard Explorer pagination. Example GET /{digestId} or today.report

```json
{
  "digest":{
    "id":"11111111-1111-1111-1111-111111111111",
    "digestDate":"2026-12-17",
    "discoveryCutoffAt":"2026-12-16T23:45:00Z",
    "generatedAt":"2026-12-16T23:45:12Z",
    "publishedAt":"2026-12-17T00:00:05Z",
    "jobCount":0,"newJobCount":0,"additionalCount":0,"matchingMode":"None"
  },
  "items":[],"reviewed":0,"remaining":0
}
```

The digest object is DigestSummary. Its matchingMode is None, RuleOnly, Hybrid or Mixed. History returns `{items, pagination}` with page, pageSize, totalItems, totalPages, hasNextPage and hasPreviousPage. Detail returns every original entry in rank order, maximum 20.

- DigestEntry.rank is one-based. selectionReason is NewlyDiscovered or AdditionalPick.
- snapshot is immutable Assessment with matchScore, rankingScore, evidenceCoverage, matchGrade, analysisMode, breakdown and evidence. Scores are 0–100, coverage 0–1. Grades Excellent, Strong, Good, Partial and Low. Item modes RuleOnly and Hybrid. Breakdown entries contain name, weight, rule, ai, score and state. Evidence contains nullable roleMatch, skillMatch and experienceMatch plus matchedSkills, relatedSkills, missingSkills, unknownRequirements, strengths, concerns and summary. Render as text.
- job is the live [Explorer JobItem](phase-3-job-explorer-contract.md), including personal state, availability, hasEligibleApplicationUrl, companyId and companyReportAt. Use GET /api/v1/jobs/{jobId} for the current application destination. Never use an old URL. Link to [company details](phase-7-company-intelligence-contract.md) only with a company ID.
- Filter entries with reviewed=false for To Review. All Jobs includes every entry, even closed ones. Reviewed means currently ignored or submitted. Saving, opening and expiry do not count. Restoring or correcting to NotApplied can return the item to review. Preserve original ranks. Use the [existing personal actions](phase-4-personal-job-management-contract.md) then reread detail for updated progress.

## Manual commute only

POST /api/v1/commute/runs using the [Phase 6 response contract](phase-6-commute-intelligence-contract.md). For a batch send `{"mode":"Digest","digestId":"11111111-1111-1111-1111-111111111111"}`. For one job include jobId in the same body. The server resolves membership from the authenticated owner's published edition and selects eligible jobs in rank order. No client job array. Historical items must still qualify. POST /api/v1/commute/jobs/{id}/route-preview uses the existing independent preview rules. Keep estimates and geometry transient. No automatic request on display.

## Errors

400 malformed settings, CSRF, pagination or invalid commute input. 401 unauthenticated, 403 insufficient role, 404 invalid or foreign Digest (including commute lookup). A valid owned Digest with no eligible requested commute jobs returns 409, as do missing origin and busy states. Commute may return 503 when unavailable. Treat missing data as distinct from a successful empty edition. No internal run owners or provider responses are returned.
