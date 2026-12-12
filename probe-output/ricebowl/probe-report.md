# Ricebowl — probe report (Phase 2G, 2026-12-12)

**Conclusion: CRAWLABLE.** Public server-rendered pages, no login, no challenge. Shares one platform and job database with MauKerja ([maukerja/probe-report.md](../maukerja/probe-report.md)); one adapter class (`RicebowlMauKerjaAdapter`) serves both, distinguished by `JobSource` code and configuration.

## What was requested

10 requests in 2 rounds (limit 20 per round), sequential, 3–6 s randomized gaps, honest user agent, no cookies. Logged in [`requests.jsonl`](requests.jsonl); raw bodies in `round-XX/`.

| Round | Requests | Status |
|---|---|---|
| 01 | `robots.txt`, `sitemap.xml` (index), `/` | all 200 |
| 02 | `rb_job.xml` (index of `rb_job1.xml`, `rb_job2.xml`), `/jobsearch/all-jobs`, `rb_job1.xml` (9.9 MB, 50,000 URLs), 4 detail pages | all 200 |

## robots.txt

`User-agent: *` disallows `/jobs/`, `/job?`, `/api/*`, `/search/*` and similar; detail pages `/job/{id}-{slug}` and `/jobsearch` are not disallowed. ClaudeBot and GPTBot are disallowed entirely. The crawler uses only the job sitemap and `/job/{id}-{slug}` detail pages; it calls no `/api/*` endpoint.

## Where the data is

- **Sitemap** `rb_job.xml` → `rb_job1.xml` (newest), `rb_job2.xml`. Entries are sorted newest first and `<lastmod>` is a real date (in the sample: 17 × 2026-12-12, 8 × 2026-12-11, older dates further down), so a lastmod window (default 2 days) selects recent jobs. Only `rb_job1.xml` is read per run.
- **Detail** `/job/{id}-{slug}`: Nuxt SSR with JSON-LD `JobPosting`: `identifier.value` (10-character id, e.g. `80ZIiYzgRF`), title, hiringOrganization, description, `employmentType` (array), `occupationalCategory`, `datePosted`, `validThrough`, `baseSalary`, `jobLocation`. Page language English.
- **List** `/jobsearch/all-jobs` has a JSON-LD `ItemList`; not needed because the sitemap is better.
- **External id**: the 10-character id from the URL / `identifier.value`. Phase 2F/SerpApi stored `{id}-{slug}` for some listings; the Phase 2G persistence upgrades such a listing to the bare id instead of creating a duplicate.
- Part-time pay is reported with `unitText: MONTH` even when it is hourly (MYR 12–24); it is stored as reported.

## Templates

`ricebowl-maukerja.detail.v1.json` (`verified: true`), shared with MauKerja, verified against the saved detail pages (`Fixtures/DirectSources/ricebowl-detail-*.html`).

## Blocking

None observed. Stop rules as for every direct source (401/403/429, challenge, login redirect → run Failed).
