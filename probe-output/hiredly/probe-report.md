# Hiredly Malaysia — probe report (Phase 2G, 2026-12-12)

**Conclusion: CRAWLABLE.** Public, server-rendered pages; no login, no Cloudflare challenge, no captcha. Adapter implemented (`HiredlyAdapter`, list mode by default).

## What was requested

11 requests in 3 rounds (limit 20 per round), sequential, 3–6 s randomized gaps, honest user agent
`JobPilot/0.1 (personal job discovery; low-frequency; contact via repository owner)`, no cookies, no proxy.
Tool: `tools/probe/PoliteProbe.cs`. Every request is logged in [`requests.jsonl`](requests.jsonl); raw bodies are in `round-XX/`.

| Round | Requests | Status |
|---|---|---|
| 01 | `robots.txt`, `sitemap-index.xml`, `sitemap-jobs.xml` (1.4 MB), `/jobs` | all 200 |
| 02 | 4 detail pages, `/jobs?page=2`, `sitemap-1-filter.xml` | all 200 |
| 03 | 1 `_next/data/{buildId}/jobs/{slug}.json` | 200 (not used, see below) |

Server: Vercel. No `cf-mitigated`, no challenge markers, no login redirect.

## robots.txt

Groups exist only for named agents (Googlebot, Bingbot, GPTBot, …) with `Allow: /`; there is no `User-agent: *` group. The user accepted not following robots.txt strictly in this phase; the crawler stays low-frequency regardless.

## Where the data is

- **List** `/jobs?page=N`: server-rendered Next.js; `<script id="__NEXT_DATA__">` → `$.props.pageProps.jobs` — 30 jobs per page, newest first (`activeAt`), pages do not overlap. Each card: `id` (UUID), `slug`, `title`, `company.name`, `stateRegion`, salary, `jobType`, `activeAt`.
- **Detail** `/jobs/{slug}`: JSON-LD `JobPosting` (title, datePosted, plain description, experienceRequirements, hiringOrganization.name, validThrough, baseSalary MYR min/max with `unitText` MONTH, jobLocation.address, employmentType FULL_TIME/INTERN …) plus `__NEXT_DATA__` `$.props.pageProps.job` (id, HTML description, requirements, careerLevel, tracks) and `jobExpired`.
- **External id**: the job UUID (`props.pageProps.job.id`); the URL slug is not an id.
- **Sitemap**: `sitemap-jobs.xml` lists ~6,354 job URLs, but every `<lastmod>` equals the sitemap generation time (2026-12-12T07:07:57Z), so lastmod cannot select recent jobs. Default discovery is therefore list pages 1..N (newest first); sitemap mode is still supported by the adapter.
- `_next/data/{buildId}/…json` works but depends on a build id that changes per deploy, so it is not used.

## Templates

`hiredly.list.v1.json` and `hiredly.detail.v1.json` (both `verified: true`) under `backend/JobPilot.Infrastructure/Discovery/Templates/`, verified against the round-01/02 pages copied to `backend/JobPilot.Tests/Fixtures/DirectSources/`.

## Blocking

None observed. The adapter stops the source's run on 401/403/429, a challenge page or a login redirect.
