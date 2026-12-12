# MauKerja — probe report (Phase 2G, 2026-12-12)

**Conclusion: CRAWLABLE.** Same platform as Ricebowl ([ricebowl/probe-report.md](../ricebowl/probe-report.md)); same adapter class and detail template, separate configuration (`mk_job.xml`, `www.maukerja.my`).

## What was requested

10 requests in 2 rounds, sequential, 3–6 s gaps, honest user agent, no cookies ([`requests.jsonl`](requests.jsonl)): `robots.txt`, `sitemap.xml`, `/`, `mk_job.xml`, `/jobsearch/all-jobs`, `mk_job1.xml` (9.9 MB, 50,000 URLs), 4 detail pages. All HTTP 200.

## Findings

- robots.txt: same rules as Ricebowl (`/jobs/`, `/job?`, `/api/*`, `/search/*` disallowed for `*`; detail `/job/{id}-{slug}` allowed; ClaudeBot/GPTBot disallowed).
- Sitemap `mk_job.xml` → `mk_job1.xml`, `mk_job2.xml`, newest first with real dates.
- Detail JSON-LD `JobPosting` identical in structure to Ricebowl; page language **Malay** (`lang="ms"`). The same job id appears on both sites with a Malay slug/title/category on MauKerja (e.g. `80ZIiYzgRF-part-time-pembantu-jualan-…` vs Ricebowl `80ZIiYzgRF-part-time-sales-assistant-…`). 26 of 30 list ids sampled were present on both sites.
- Original Malay text is kept in the listing (`OriginalTitle`, `OriginalDescription`); both listings attach to one `Job` through the shared 10-character id (`SharedIdentitySources`).
- SerpApi links sometimes point to `https://www.maukerja.my/en/job/{id}-{slug}`; the URL mapper extracts the same 10-character id so they match the directly crawled listing.

## Blocking

None observed.
