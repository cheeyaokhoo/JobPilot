# Indeed Malaysia — Probe Report

| Item | Value |
|---|---|
| Source code (planned) | `indeed` |
| Probe date | 2026-12-09 (Asia/Singapore, UTC+8) |
| Entry point | `https://malaysia.indeed.com/jobs?q={keyword}&l={location}` |
| Transport | Plain `HttpClient`: rounds 1–2 on Windows PowerShell 5.1 (.NET Framework 4.8), round 3 on **.NET 10** (the planned production transport) |
| Request headers | Desktop Chrome User-Agent (configurable), `Accept: text/html,...`, `Accept-Language: en-MY,en;q=0.9`, gzip/deflate, automatic redirects |
| Politeness | One request at a time; randomized 4–6 s delay between requests; per-round cap 30 (never approached); each run stops on the first block response |

## Conclusion: BLOCKED

**Plain `HttpClient` cannot load Indeed search results. Every request returned HTTP 403 with a Cloudflare managed challenge.**

Evidence recorded on every attempt:

- `Server: cloudflare`, `Cf-Mitigated: challenge`, `CF-RAY: …-SIN`, `Set-Cookie: __cf_bm=…`;
- response body is Indeed's Cloudflare security-check page with `<title>Security Check - Indeed.com</title>`, the text *“Additional Verification Required”*, and *“Enable JavaScript and cookies to continue”*;
- `robots.txt` is reachable (HTTP 200) and saved as `robots.txt` in this directory. Its `User-agent: *` group disallows `/viewjob` and `/m/viewjob`; it also lists many other disallowed paths.

Because the block happens before search results render, **no job listing or detail HTML was ever returned**. Listing layout, detail fields, JSON-LD/embedded-JSON availability, detail-link format, and pagination could not be observed, so no extraction template can be produced from this probe. Per the briefing, the formal Indeed scraper is **not implemented** and no template file is added.

## Request log (all saved under this directory)

| Round | UTC time | URL | HTTP | Body bytes | Saved sample | Notes |
|---|---|---|---|---|---|---|
| — | 2026-12-09T07:36Z | `https://malaysia.indeed.com/robots.txt` | 200 | 13,731 | `robots.txt` | policy fetched successfully; `User-agent: *` disallows `/viewjob`, `/m/viewjob` |
| 1 | 2026-12-09T07:37:59Z | `/jobs?q=software+engineer&l=Kuala+Lumpur` | 403 | 27,585 | `round-01/001-…html` | security-check page |
| 1 | 2026-12-09T07:38:04Z | `/jobs?q=dotnet+developer&l=Kuala+Lumpur` | 403 | 27,525 | `round-01/002-…html` | same security-check page |
| 2 | 2026-12-09T07:39:32Z | `/jobs?q=c%23+developer&l=Kuala+Lumpur&start=10` | 403 | 27,623 | `round-02/001-…html` | `Cf-Mitigated: challenge` recorded |
| 3 | 2026-12-09T07:42:56Z | `/jobs?q=software+engineer&l=Kuala+Lumpur` | 403 | 27,519 | `round-03/001-…html` | **.NET 10 HttpClient**, `Cf-Mitigated: challenge` |
| 4 | 2026-12-09T07:46:42Z | `/jobs?q=software+engineer&l=Kuala+Lumpur` | 403 | 27,520 | `round-04/001-…html` | later single-request re-check; block persists |

Total: 7 requests to the domain (including `robots.txt`). Round 1 was run before the stop-on-block guard was added to the probe tool and made two requests instead of stopping after the first 403; rounds 2–4 stop immediately. After the block was confirmed, only the one-request round 4 re-check was made; no bypass was attempted.

## What was checked and what remains unverified

| Question | Result |
|---|---|
| Can a plain `HttpClient` obtain content? | **No** — HTTP 403 Cloudflare security check on the search page |
| Is content server-rendered or JS-rendered? | **Unverified** — the challenge page replaces the real page; cannot conclude either way |
| `application/ld+json` JobPosting present? | **Unverified** |
| Embedded JSON state (`window.mosaic…`, `_initialData`, etc.)? | **Unverified** |
| Listing card / detail link / `jk` extraction | **Unverified** |
| Pagination (`start=10`, etc.) | URL shape `start` is documented in `robots.txt` allow rules, but the page was never served; runtime behavior **unverified** |
| Detail fields (title, company, location, salary, employment type, published date, description, external ID) | **Unverified** |
| Block type | Cloudflare managed challenge (not a login wall, not HTTP 429) |
| Login wall observed? | No — blocked earlier |

## Bypass policy

None of the prohibited techniques was used: no proxy rotation, no stealth/anti-fingerprint patching, no CAPTCHA solving, no injected cookies or session borrowing, no Playwright/Selenium. The block is reported as-is.

## Recommendation

Do not ship an Indeed scraper from this probe. Options for the user:

1. **Official API / approved data feed** for Indeed Malaysia.
2. **Google Jobs API** as the data route.
3. **DeepSeek Fetch** as an explicitly chosen alternative transport. For context only: a harness-side fetch of the same search URL also received HTTP 403 on the same day, so that route is not a drop-in fix for Indeed.
4. **Offline template work from saved pages** if the user exports list/detail pages from a normal browser session.

Re-probe with `tools/probe/Invoke-Probe.ps1` (PowerShell transport) or `tools/probe/HttpProbe.cs` (.NET 10 transport) if the network route or permission changes. Both honor the one-request-at-a-time, 3–6 s delay, and per-round request cap rules.

## Files

- `robots.txt` — policy fetched during the probe
- `round-01/` — two search-result attempts, full HTML + response metadata + `summary.json`
- `round-02/` — confirmation attempt with the `Cf-Mitigated: challenge` header captured
- `round-03/` — .NET 10 `HttpClient` confirmation
- `requests.jsonl` — append-only request log for rounds 1–2
