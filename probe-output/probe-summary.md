# Phase 2G direct-source probe (2026-12-12)

| Source | Requests | Conclusion | Report |
|---|---|---|---|
| Hiredly | 11 in 3 rounds, all 200 | **Crawlable** — SSR Next.js list (`__NEXT_DATA__`, 30/page) and JSON-LD detail; sitemap lastmod uninformative | [hiredly/probe-report.md](hiredly/probe-report.md) |
| Ricebowl | 10 in 2 rounds, all 200 | **Crawlable** — job sitemap with real lastmod, JSON-LD detail, 10-char id | [ricebowl/probe-report.md](ricebowl/probe-report.md) |
| MauKerja | 10 in 2 rounds, all 200 | **Crawlable** — same platform as Ricebowl, Malay text, same ids | [maukerja/probe-report.md](maukerja/probe-report.md) |
| MYFutureJobs | 6 in 2 rounds, all 200 | **Blocked for plain HTTP** — Angular SPA shell on every URL, data only via browser-side credentialed API; not implemented, kept disabled | [myfuturejobs/probe-report.md](myfuturejobs/probe-report.md) |

Tool: `tools/probe/PoliteProbe.cs` (sequential, randomized 3–6 s gaps — 6–10 s for MYFutureJobs —, honest user agent, no cookies, stops on 401/403/429/challenge/login). No block, challenge or login page was met. Raw responses larger than 1 MB are git-ignored; their metadata stays in `requests.jsonl` / `summary.json`.

---

# JobPilot — JobStreet / Indeed probe summary (2026-12-09)

## Result

| Source | Entry probed | Conclusion | Detail report |
|---|---|---|---|
| JobStreet Malaysia | `https://my.jobstreet.com/jobs` + `/{keyword}-jobs` forms | **BLOCKED** — HTTP 403 Cloudflare managed challenge on every request, including `robots.txt` | [jobstreet/probe-report.md](jobstreet/probe-report.md) |
| Indeed Malaysia | `https://malaysia.indeed.com/jobs?q=…&l=…` | **BLOCKED** — HTTP 403 Cloudflare security check on every search page | [indeed/probe-report.md](indeed/probe-report.md) |

No job data was collected. Both sources were blocked at the CDN edge before any HTML job content was served, so this probe could not determine whether the data would be server-rendered, in `application/ld+json`, or in embedded JavaScript state. No extraction templates, adapters, database tables, migrations, or keyword extraction were added: the briefing says a source blocked during probe must not get formal scraping logic, and the user decides the alternative route.

## What was actually done

- 4 probe rounds per source: rounds 1–2 with the PowerShell / .NET Framework `HttpClient`, round 3 with the **.NET 10 `HttpClient`** that the production adapter would use, and round 4 as a later single-request persistence re-check. Every round still returned HTTP 403 with the same Cloudflare challenge (`Cf-Mitigated: challenge`).
- Requests were strictly sequential, with randomized 4–6 s delays, well below the 30-requests-per-round cap; each run stopped on the first 403/`Cf-Mitigated: challenge` response. No request was made after a source was confirmed blocked in a round.
- Raw response bodies, status codes, full response headers, block-page indicators, and per-round summaries are saved under `probe-output/{source}/round-XX/`.
- No bypass technique was used: no proxy rotation, stealth/fingerprint patching, CAPTCHA solving, cookie injection, login impersonation, or Playwright/Selenium.
- One early harness invocation passed two URLs as a single PowerShell argument and requested a malformed path; that response was discarded, is not used as evidence, and does not appear in the reports.

## Why the block is credible (not just a bad request)

- Both responses carry `Cf-Mitigated: challenge` and the edge `CF-RAY: …-SIN` header.
- JobStreet returns the Cloudflare “Just a moment...” interstitial; Indeed returns its “Security Check - Indeed.com” / “Additional Verification Required” page.
- The same result occurs with the production-equivalent .NET 10 `HttpClient` (round 3), so it is not a PowerShell/.NET Framework artefact, and it persisted in the round 4 re-check (2026-12-09T07:46Z) with the same challenge signature.
- JobStreet `robots.txt` is itself 403; Indeed `robots.txt` loads but disallows `/viewjob` for unspecified agents.
- The harness-side web fetch (a different transport, not part of the delivered scraper) got HTTP 200 from JobStreet but HTTP 403 from Indeed on the same day, so a different route could help JobStreet but not Indeed.

## Decision needed

The briefing requires the user to choose the alternative route before any source-specific code is written. A separate brief with the researched official/integration options and what each requires is in [access-options.md](access-options.md). In short:

1. Approved feed / official API / written permission (JobStreet terms restrict automated collection). SEEK's developer API is official but needs approval and is oriented to job posting/ad management; Indeed's old Publisher job-search API is retired and current partner APIs need credentials.
2. Google Jobs API — note that Google Cloud Talent Solution searches a job inventory you supply, not Google's job index.
3. DeepSeek Fetch (or another explicitly approved transport) — note the constraint that the scraper must use `IHttpClientFactory` would have to be revisited.
4. Offline template design (recommended): the user supplies saved list/detail pages from a normal browser session into [`probe-samples/`](../probe-samples/README.md), and the template + extractor work is built against those fixtures without contacting the sites.

## How to re-probe

- PowerShell transport: `tools/probe/Invoke-Probe.ps1` with a URL list from `tools/probe/urls/`.
- .NET 10 transport: `dotnet run --file tools/probe/HttpProbe.cs -- <source> <output-dir> <url>`.
- Both read `probe-output/` as the default output root, append to `requests.jsonl`, save `summary.json`, and stop a run on 403/429/block-page detection.
