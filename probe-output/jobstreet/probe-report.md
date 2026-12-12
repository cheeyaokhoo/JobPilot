# JobStreet Malaysia — Probe Report

| Item | Value |
|---|---|
| Source code (planned) | `jobstreet` |
| Probe date | 2026-12-09 (Asia/Singapore, UTC+8) |
| Entry point | `https://my.jobstreet.com/jobs` |
| Search page form | `https://my.jobstreet.com/{keyword}-jobs` and `https://my.jobstreet.com/{keyword}-jobs/in-{location}` (not observable; see below) |
| Transport | Plain `HttpClient`: rounds 1–2 on Windows PowerShell 5.1 (.NET Framework 4.8), round 3 on **.NET 10** (the planned production transport) |
| Request headers | Desktop Chrome User-Agent (configurable), `Accept: text/html,...`, `Accept-Language: en-MY,en;q=0.9`, gzip/deflate, automatic redirects |
| Politeness | One request at a time; randomized 4–6 s delay between requests; per-round cap 30 (never approached); each run stops on the first block response |

## Conclusion: BLOCKED

**Plain `HttpClient` cannot load JobStreet. Every request returned HTTP 403 with a Cloudflare managed challenge.**

Evidence recorded on every attempt:

- `Server: cloudflare`, `Cf-Mitigated: challenge`, `CF-RAY: …-SIN`, `Content-Security-Policy` pointing at `challenges.cloudflare.com`;
- response body is the Cloudflare interstitial with `<title>Just a moment...</title>` and the text *“Enable JavaScript and cookies to continue”*;
- `https://my.jobstreet.com/robots.txt` itself returns HTTP 403 on the same transport.

Because the block happens at the edge, **no job listing or detail HTML was ever returned**. Listing layout, detail fields, JSON-LD/embedded-JSON availability, detail-link format, and pagination could not be observed, so no extraction template can be produced from this probe. Per the briefing, the formal JobStreet scraper is **not implemented** and no template file is added.

## Request log (all saved under this directory)

| Round | UTC time | URL | HTTP | Body bytes | Saved sample | Notes |
|---|---|---|---|---|---|---|
| — | 2026-12-09T07:36Z | `https://my.jobstreet.com/robots.txt` | 403 | — | not saved | robots policy itself is blocked for this client |
| 1 | 2026-12-09T07:37:53Z | `https://my.jobstreet.com/jobs` | 403 | 5,547 | `round-01/001-…html` | Cloudflare “Just a moment...” page |
| 1 | 2026-12-09T07:37:58Z | `https://my.jobstreet.com/software-engineer-jobs` | 403 | 5,569 | `round-01/002-…html` | same challenge page |
| 2 | 2026-12-09T07:39:26Z | `https://my.jobstreet.com/software-engineer-jobs/in-Kuala-Lumpur` | 403 | 5,696 | `round-02/001-…html` | `Cf-Mitigated: challenge` recorded |
| 3 | 2026-12-09T07:42:51Z | `https://my.jobstreet.com/software-engineer-jobs` | 403 | 5,548 | `round-03/001-…html` | **.NET 10 HttpClient**, `Cf-Mitigated: challenge` |
| 4 | 2026-12-09T07:46:37Z | `https://my.jobstreet.com/software-engineer-jobs` | 403 | 5,552 | `round-04/001-…html` | later single-request re-check; block persists |

Total: 7 requests to the domain (including `robots.txt`). Round 1 was run before the stop-on-block guard was added to the probe tool and made two requests instead of stopping after the first 403; rounds 2–4 stop immediately. After the block was confirmed, only the one-request round 4 re-check was made; no bypass was attempted.

## What was checked and what remains unverified

| Question | Result |
|---|---|
| Can a plain `HttpClient` obtain content? | **No** — HTTP 403 Cloudflare challenge on every path, including `robots.txt` |
| Is content server-rendered or JS-rendered? | **Unverified** — the challenge page replaces the real page; cannot conclude either way |
| `application/ld+json` JobPosting present? | **Unverified** |
| Embedded JSON state (`__NEXT_DATA__`, `window.__*STATE__`)? | **Unverified** |
| Listing card / detail link / external job ID location | **Unverified** |
| Pagination mechanism | **Unverified** |
| Detail fields: title, company, location, salary, employment type, published date, description, external ID | **Unverified** |
| Block type | Cloudflare managed challenge (not a login wall, not HTTP 429) |
| Login wall observed? | No — blocked earlier |

## Bypass policy

None of the prohibited techniques was used: no proxy rotation, no stealth/anti-fingerprint patching, no CAPTCHA solving, no injected cookies or session borrowing, no Playwright/Selenium. The block is reported as-is.

## Recommendation

Do not ship a JobStreet scraper from this probe. The briefing makes the access route a user decision. Options:

1. **Written permission / approved feed / official API.** JobStreet's terms restrict automated collection; an approved feed or written permission would remove the block question.
2. **Google Jobs API** as the data route.
3. **DeepSeek Fetch / harness fetch** as an alternative transport, if the user explicitly chooses it. For context only: on the same day a harness-side fetch (not the delivered scraper) received HTTP 200 for `https://my.jobstreet.com/jobs`, so the page is reachable over another transport/network path. That path is outside the `IHttpClientFactory` scraper design and outside the no-browser-automation rule, so it is not used here.
4. **Offline template work from saved pages.** If the user exports list/detail pages from a normal browser session, the probe can be completed against those fixtures without touching the site.

Re-probe with `tools/probe/Invoke-Probe.ps1` (PowerShell transport) or `tools/probe/HttpProbe.cs` (.NET 10 transport) if the network route or permission changes. Both honor the one-request-at-a-time, 3–6 s delay, and per-round request cap rules.

## Files

- `round-01/` — two list-page attempts, full HTML + response metadata + `summary.json`
- `round-02/` — confirmation attempt with the `Cf-Mitigated: challenge` header captured
- `round-03/` — .NET 10 `HttpClient` confirmation
- `requests.jsonl` — append-only request log for rounds 1–2
