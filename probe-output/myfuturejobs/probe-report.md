# MYFutureJobs — probe report (Phase 2G, experimental, 2026-12-12)

**Conclusion: BLOCKED for plain HTTP collection (browser rendering required). No adapter or template implemented; the `myfuturejobs` JobSource is seeded with `IsEnabled = false` and an unavailable placeholder adapter.**

## Domains

| Domain | Role |
|---|---|
| `candidates.myfuturejobs.gov.my` | Job seeker portal: job search and job detail (Angular single-page app, root element `<swipe-root>`) |
| `myfuturejobs.gov.my` | Information site (WordPress/Yoast) |

## What was requested

6 requests in 2 rounds (limit 10 per round), sequential, 6–10 s gaps, honest user agent, no cookies ([`requests.jsonl`](requests.jsonl)). All HTTP 200.

| Round | Request | Result |
|---|---|---|
| 01 | `candidates…/robots.txt` | 39 KB Cloudflare-managed file: `User-agent: *` with `Content-Signal: search=yes, ai-train=no, use=reference` and `Allow: /`; many AI crawlers disallowed |
| 01 | `candidates…/sitemap.xml` | not a sitemap: the same 36,446-byte SPA shell |
| 01 | `candidates…/search-jobs?what=Software developer` | the same SPA shell, no job data |
| 01 | `myfuturejobs.gov.my/robots.txt` | Yoast block: `Disallow: /wp-json/`, `Disallow: /?rest_route=`, sitemap `sitemap_index.xml` |
| 02 | `candidates…/search-jobs/description?jobId=…` | the same SPA shell, no job data |
| 02 | `candidates…/main.<hash>.js` (5.2 MB) | app bundle: data comes from a separate JSON backend (`${basePath}/jobs`, `/vacancies/…`), many calls with `withCredentials`, captcha error codes in the client |

`/wp-json/` and `/?rest_route=` were not requested. No login-protected page was opened. No undocumented API endpoint was called.

## Why it stops here

- Every candidate-portal URL (search, detail, even `sitemap.xml`) returns the same empty Angular shell; job titles, companies and descriptions only appear after browser-side JavaScript calls a separate backend.
- Collecting would need browser automation (out of scope, not approved) or calling an undocumented, credential-oriented API (not a published interface; the brief says not to bypass or expand scope).
- So the stop condition "only browser rendering works" applies. Language could not be sampled from server HTML; a browser-rendered sample seen earlier was English (Permanent/Contract, "1 day ago").

## Recommendation

Keep `myfuturejobs` disabled. If it is wanted later, ask PERKESO/MYFutureJobs for an official feed or API, or rely on SerpApi Google Jobs links that point to MYFutureJobs (they are kept as `other` listings). A test (`DirectSourceTemplateTests`) asserts that the saved shell contains no job data, and the scheduler tests assert the disabled source never runs.
