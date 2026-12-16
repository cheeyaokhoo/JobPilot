# Phase 3C Job Explorer frontend

The frontend uses the Phase 3B API exactly as documented in the [Job Explorer contract](phase-3-job-explorer-contract.md) (`GET /api/v1/jobs`, `/api/v1/jobs/{id}`, `/api/v1/jobs/filter-options`). No backend or contract change was needed. The Development OpenAPI document at `/openapi/v1.json` was compared with the TypeScript types in `frontend/src/types/jobs.ts` on 2026-12-15: field names, nullability and enum values match.

## Screens and routing

- `/jobs` (any signed-in user): search bar, quick filters, an **All filters** side panel, active-filter chips, result list with sort, page size (20 / 50) and pagination, and a detail panel.
- The selected job is the `job` query parameter: `/jobs?job=<id>` opens a job directly, with or without other filters.
- Desktop (≥ 1024 px): list on the left, details on the right in a sticky panel that scrolls on its own. Selecting a job replaces the history entry, so the list and filters stay where they are.
- Small screens: one column. Selecting a job shows full-width details with **Back to results**; selecting adds a history entry, so the phone Back button also returns to the list at the same scroll position.
- Main navigation has a **Jobs** link; the Home page links to Job Explorer. Job Explorer never reads the Search Profile.

## URL and request rules

- Search state lives in the page URL with the API's own query keys (`q`, `location`, `company`, `employmentType`, `workArrangement`, `source`, `availability`, `publishedFrom`, `publishedTo`, `hasApplicationUrl`, `salaryQuality`, `minSalary`, `maxSalary`, `salaryCurrency`, `salaryPeriod`, `includeUndisclosedSalary`, `sort`, `page`, `pageSize`). The same string, without `job`, is sent to `GET /api/v1/jobs`.
- Query strings are built with `URLSearchParams` in a fixed key order (`frontend/src/jobs/query.ts`), so `C#` is sent as `C%23` and `C++` as `C%2B%2B`. Blank values, empty lists and backend defaults (`availability=Active,Candidate`, `MYR`, `Monthly`, `latest`, page 1, page size 20) are omitted, because the API rejects empty values, duplicate keys and unknown keys.
- Reading the URL keeps only the first value of each known key, so a hand-edited URL cannot create a duplicate or unknown key. Unsupported enum values are passed through, and the API's 400 is shown with a **Reset filters** action.
- Keyword and location are sent only when the search is submitted (button or Enter), not on each keystroke. Checkbox filters apply on change. The salary panel and the All filters panel apply their draft together.
- Any change to search or filter criteria returns to page 1. Sort and page size also return to page 1.

## Filters

- Every option list comes from `GET /api/v1/jobs/filter-options`; the UI only maps known values to readable labels and shows any unknown value in a readable form.
- Values in one category are OR, categories are AND (backend semantics).
- Availability: clearing every option falls back to the default (Active and Candidate); it is never sent empty. Candidate is labelled **Unverified**.
- Salary: minimum/maximum are checked before sending (0–9,999,999,999.99, at most two decimals, min ≤ max). The panel explains that only reliable salaries in the same currency and period are compared, without conversion. "Include undisclosed salary" only matters with a range.
- Publication dates must be in order (start ≤ end).
- Each applied value has a removable chip; **Clear all** keeps sort and page size.

## Details

- Description, salary text and every other source text are rendered as React text (line breaks kept), never as HTML.
- The application button opens `application.url` unchanged in a new tab with `rel="noopener noreferrer"`. It states the destination category and whether the listing is verified, and that reachability is not guaranteed. Without an eligible link, the panel says so.
- Salary shows the range with currency and period, a quality badge, the original wording and warning codes as readable labels.
- Each source listing shows its availability and its deadline when known. Published, first-found and last-verified times are shown.

## Errors

| Response | Behaviour |
|---|---|
| 400 (list) | "Some search filters are not supported", the field messages, and **Reset filters** |
| 400 (detail, malformed id) / 404 `JOB_NOT_FOUND` | Message in the detail panel, no retry |
| 401 | The existing API client signs the user out; RequireAuth sends them to `/login` and back to the same URL afterwards |
| 403 | "Your account does not have access to job listings" |
| Network failure / 5xx | Message and **Try again**; nothing is mocked |
| Filter options fail | Results still load; filter controls are disabled with a **Retry** button |

Read-only requests use the existing `apiRequest` with credentials and no CSRF header.

## Phase 3D acceptance

The detail client now rejects non-UUID paths locally with the existing invalid-link message, including reserved filter-options and dot segments. The API still validates incoming IDs. Mobile detail navigation remembers the originating history key and scroll offset across Back → Forward → Back to results. See [acceptance evidence](../development/phase-3-acceptance.md) and the [Windows proxy setup](../../README.md).

## Original Phase 3C verification (2026-12-15)

- `npm test`: 162 passed (128 existing + 34 new: 15 query/format unit tests, 19 page tests with mocked API routes).
- `npm run build`: succeeded.
- Manual check against the real API: the API ran on a scratch **copy** of the development database with a temporary test account (the development database was not modified; it still has 0 users). Verified the default list (30 Active + Candidate jobs), detail, `C#` search, salary filter, drawer, chip removal, empty state, malformed-id 400, 404, and the mobile list → details → back flow with restored scroll position.
- Node 24.8.0 is used; `jsdom` declares Node ≥ 24.15.0 (existing warning, not changed).
