# My Jobs · Phase 4C integration contract

Use the existing Identity cookie with credentials included. Admin and User see only their own workspace. Never send owner IDs. GET /api/v1/security/csrf-token after authentication and send requestToken in X-XSRF-TOKEN on every mutation, including bodyless PUT and DELETE. Send application/json for bodies. See /openapi/v1.json in Development. Use the existing [Explorer contract](phase-3-job-explorer-contract.md) for job fields. Dates are UTC ISO 8601 with Z. Identifiers are UUIDs. Render notes and locations as text only.

## Explorer addition

Each JobItem (including detail.job) gains personal, e.g. {"isSaved":false,"isIgnored":false,"applicationStatus":"NotApplied","hasApplication":false}. These are the defaults without a relationship. hasApplication distinguishes corrected NotApplied from never applied. GET /api/v1/jobs accepts includeIgnored=true (default false). All existing criteria still apply. Direct details remain accessible. Neither GET nor opening an external link writes anything. Never share cached responses between sessions.

## Routes relative to /api/v1/my-jobs

Use the global job ID as {jobId}. No request body unless shown. Mutations return 204 except interview creation. Refresh affected resources on success.

| Method | Suffix | Input or 200 response |
| --- | --- | --- |
| GET | (root) | {items: PersonalRow[], pagination} using Explorer pagination |
| GET | /summary | {saved, submitted, interviewing, offered, upcomingInterviews, ignored} integer counts |
| GET | /{jobId} | PersonalRow plus personalNotes (nullable string) |
| PUT / DELETE | /{jobId}/saved | Save / unsave |
| PUT / DELETE | /{jobId}/ignored | Ignore / restore |
| PUT | /{jobId}/notes | {"personalNotes":"Line one\nLine two"} or explicit null value to clear |
| PUT | /{jobId}/application | Explicitly mark applied once |
| PATCH | /{jobId}/application/status | {"status":"Interviewing"} |
| GET | /{jobId}/application/history | Array of {id, previousStatus, newStatus, changedAt}, oldest first |
| GET | /{jobId}/interviews | Interview array ordered by scheduledAt then ID |
| POST | /{jobId}/interviews | Interview input → 201 Interview |
| PUT | /{jobId}/interviews/{interviewId} | Replace interview, including rescheduling or cancellation |

PersonalRow = {job: JobItem, savedAt, ignoredAt, updatedAt, application, interviews}. Flag dates nullable. application is null or {id, status, appliedAt, statusChangedAt}. interviews includes all rounds, even with an interview filter. Interview input example below. Output adds id, createdAt and updatedAt. Optional text defaults to null on replacement.

```json
{"scheduledAt":"2027-01-12T10:00:00+08:00","interviewType":"Video","locationOrMeetingLink":null,"notes":"Round 2","status":"Scheduled"}
```

Require explicit Z or ±HH:mm with seconds and optional 1–7 fractional digits. Past times allowed. InterviewType is Phone, Video, OnSite, Other or Unknown. Status is Scheduled, Completed or Cancelled. Location limit 2000, notes limit 10000 UTF-16 units, whitespace-only becomes null, NUL forbidden. Preserve line breaks. No link fetching.

Application statuses are NotApplied, Applied, Screening, Interviewing, Offered, Accepted, Rejected, Withdrawn, Declined. Use named strings. Any change allowed. Mark creates NotApplied → Applied and clears ignored. Repeating mark never resets progress. PATCH to NotApplied retains the record, original appliedAt, interviews and history. Reactivate with PATCH. Same status adds no event. Interviews never change progress.

## Query

Example GET /api/v1/my-jobs?view=applications&applicationStatus=Screening&pageSize=20

- view = all (default, includes neutral rows), saved, ignored, applications (includes corrected records), interviews (jobs with rounds).
- q trimmed literal substring in title, company or description, max 200, database lower-case matching. Optional single applicationStatus (requires record), interviewStatus (any matching round), isSaved and isIgnored booleans. AND all conditions.
- sort = updated (default), saved, ignored, applied, statusChanged (descending, missing last), interview (earliest matching schedule ascending, missing last). Job ID breaks ties. page positive Int32 default 1, pageSize 1–100 default 20. No availability restriction.
- Summary ignores filters. Count flags independently. submitted counts every application except NotApplied, interviewing and offered count current exact statuses. upcomingInterviews counts Scheduled rounds at or after the evaluation instant regardless of parent status.

Flags are exclusive. Saving clears ignored. Ignoring clears saved and fails for any existing application including corrected records. Removing flags preserves everything else. Same-state operations preserve timestamps. Notes can create neutral rows. Global lifecycle never changes private records. Writes serialize in short transactions, last committed edit wins. Refresh after ambiguous network failures before retrying interview POST.

Errors use Problem Details where available. 400 invalid input or CSRF (field errors on validation), 401 missing session (possibly empty), 404 missing or inaccessible relationship, job, application or round, including unmatched UUID routes. 409 APPLICATION_EXISTS when ignoring a tracked application. Missing relationships are created only by save, ignore, notes and mark. Removing absent flags on existing jobs succeeds.
