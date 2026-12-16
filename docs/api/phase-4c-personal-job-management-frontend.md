# Phase 4C Personal Job Management frontend

The frontend uses the Phase 4B API exactly as documented in the [personal job management contract](phase-4-personal-job-management-contract.md) and the `personal` / `includeIgnored` additions to the [Job Explorer contract](phase-3-job-explorer-contract.md). No backend, schema, migration or contract change was made. On 2026-12-15 the runtime OpenAPI document (`/openapi/v1.json`, disposable SQLite copy) was compared with `frontend/src/types/myJobs.ts`: all 14 `/api/v1/my-jobs` routes, the request and response schemas, and the enum values match.

## Screens and routing

- `/my-jobs` (any signed-in user), linked from the main navigation as **My jobs**:
  - Six statistic cards from `GET /my-jobs/summary`: saved, applications, interviewing, offers, upcoming interviews and ignored. Each card links to the matching view or filter.
  - View tabs: All, Saved, Applications, Interviews, Ignored.
  - Keyword search (sent on submit only), application status and interview status filters, sort, page size (20 / 50) and pagination.
  - A record panel for the selected job (`?job=<id>`).
- The page URL holds `view`, `q`, `applicationStatus`, `interviewStatus`, `sort`, `page`, `pageSize` and `job`. Defaults are omitted (each view has its own default sort). Values are read once each, and invalid values fall back to defaults, so the API never receives duplicate, empty or unknown keys. The API search string has a fixed key order, without `job`.
- Desktop (≥ 1024 px): list on the left, record on the right. Small screens: one column, **Back to my jobs**, and the scroll position is restored.
- A page beyond the last one (for example after the last row on a page is removed) moves to the last page with a replaced history entry.

## Record panel

- Listing state comes from the shared job (`Listing: Active`, `Unknown`, `Expired` …) and is shown separately from the personal application status. When a listing has ended, the panel says the user's own records are kept, and every control stays available.
- **Save / Saved** toggle (`aria-pressed`), **Ignore / Restore**, **Mark as applied**. Messages explain side effects reported by the contract: ignoring removes the job from saved jobs, saving or applying clears ignored. Ignore is disabled, with an explanation, while the job has an application record (409 `APPLICATION_EXISTS` is also handled).
- **Application**: status badge, first-applied and last-changed times, a status selector for all nine statuses, and the status history (oldest first). Choosing **Not applied** opens a confirmation dialog that explains the history, the applied date and the interviews are kept. Changes are never inferred from interviews or listings.
- **Personal notes**: plain-text editor (10,000 characters, counter, no NUL). Whitespace-only notes are saved as `null`. Notes render as text, never as HTML. Notes can be written for a job with no other record. Unsaved edits trigger a browser `beforeunload` warning and a confirmation before switching records or leaving through header links, Back or Forward.
- **Interviews**: numbered rounds with date and time, type, status, location or meeting details, and notes. The add / edit dialog uses the browser's local time zone (shown in the dialog) and sends `YYYY-MM-DDTHH:mm:ss±HH:MM` for that date's own offset; impossible dates are rejected before sending. **Mark completed** and **Mark cancelled** send the full round. Locations and meeting links are shown as text only: they are never linked, fetched or opened.
- A 404 for `GET /my-jobs/{id}` shows "Nothing saved for this job" with neutral controls and the notes editor, so the record can be started from here.

## Job Explorer integration

- Each result card has **Save** and **Ignore** buttons outside the card link, plus Saved, Ignored and application badges from `personal`.
- The detail panel has a **Your tracking** section with the same controls, **Mark as applied**, and a link to the full record in My Jobs. Following an external **Apply on …** link never changes JobPilot state; the panel says so.
- **Show ignored jobs** adds `includeIgnored=true` to the URL and the request and shows a filter chip. Ignored jobs are hidden by default, the result count always comes from the server, and an ignored job opened by a direct link still shows its details with **Restore**.
- A card's confirmation message is cleared when the search or the open job changes.

## State and data rules

- Displayed state is always server-confirmed. After any mutation, the list, summary, record, history and interviews are reloaded, and any response for an older state is ignored. There is no optimistic display.
- Personal state lives in a scope keyed by the signed-in user's id, so switching accounts discards all personal state and loaded responses. The CSRF token is replaced on login and logout (existing behaviour).
- Every change goes through the existing API client: cookies, `X-XSRF-TOKEN`, one retry after an anti-forgery failure, and the 401 handler. No `UserId` is sent. Job and round identifiers are checked as UUIDs before a request is built.
- A button stays disabled while its request runs, so a double click sends one request. A failed request is never retried automatically. After a network error, 404 or 409, the data is reloaded and the message asks the user to check before trying again.
- Errors (400 with field details, 401, 403, 404, 409, anti-forgery, network, 5xx) are shown as text. No fake data is shown when a request fails.
- Notes are never written to `localStorage`, `sessionStorage` or any shared cache, and are not logged.

## Not included

Kanban boards, tags, résumés, email, calendar sync, reminders, auto-apply, matching, commute, company information, daily digest and deployment. There is no notes-only filter in the API, so notes are found through the All view or the job's record.

## Phase 4D integration

The data router blocks leaving a dirty record through the header, another job or browser history. Cancel keeps the draft in memory. Save clears the guard. Session expiry and logout clear private state. Token refresh, retries and unauthorized callbacks are scoped to the initiating session. Explorer feedback uses a fixed, click-through live region. Mobile view links wrap. The local time parser rejects normalized invalid times. See [acceptance evidence and migration results](../development/phase-4-acceptance.md).

## Historical Phase 4C verification (2026-12-15)

- `npx tsc --noEmit` passed. `npm test`: 233 passed in 13 files (177 existing plus 56 new). `npm run build` succeeded. No lint script is configured. `git diff --check` passed, and the new files have no trailing whitespace.
- One existing Job Explorer assertion was narrowed: instead of "the panel has no links", jobs without an application URL must have no **Apply on …** link and only internal links. This is because the new My Jobs link is expected.
- Browser check against the real API, run on a disposable copy of the development SQLite database migrated to `AddPersonalJobs` (130 jobs and 219 listings intact; integrity and foreign-key checks clean), with HTTPS through the trusted development certificate and two temporary accounts. Steps: save, see it in My Jobs, ignore, hidden by default, **Show ignored jobs**, restore, mark applied, Applied → Screening → Interviewing with history, notes create and edit (rendered as text), two interview rounds, complete one and reschedule the other (stored in UTC from local time), summary counts, an `Unknown`-availability job kept under Applications and corrected to **Not applied**, then sign in as a second user, who sees none of the first user's data, including through a direct record link.
- Layouts at 1440, 1024 and 390 px have no horizontal overflow. That check found an 11 px overflow on My Jobs at 390 px, which was fixed (a shrinkable grid column and a wrapping sort row).
- The development database was not migrated or changed (its SHA-256 hashes match before and after). The disposable database, accounts, certificate export and servers were removed. The scheduler stayed off, and no external job service, SerpApi, DeepSeek or Google Maps request was made.
- Not run: PostgreSQL. Node 24.8.0 is below the version the jsdom test dependency requests (24.15.0); tests pass regardless.
