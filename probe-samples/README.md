# Offline probe samples (user-supplied)

This directory is the intake point for option F in [probe-output/access-options.md](../probe-output/access-options.md): complete the Probe with saved pages from a normal browser session instead of live scraping, because both JobStreet and Indeed currently answer our `HttpClient` with Cloudflare HTTP 403 (`Cf-Mitigated: challenge`).

## What to save

For each source, save **logged-out public pages only** (no account pages, no application forms, no personal data):

- `probe-samples/jobstreet/`
  - 1–2 list pages, for example one "software engineer" search page and one with a location filter (`in-Kuala-Lumpur`);
  - 3–5 job detail pages reached from those list pages.
- `probe-samples/indeed/`
  - 1–2 search-result pages (`jobs?q=…&l=…`, optionally page 2 with `start=10`);
  - 3–5 job detail pages reached from those results.

## How to save

- Chrome/Edge: page menu → **Save page as…** → choose **Webpage, HTML Only** (a single `.html` file) or **Webpage, Complete** (an `.html` plus a `_files` folder; the resource folder can be ignored). Prefer HTML Only for simplicity.
- Firefox: **Save Page As…** → **Web Page, HTML Only**.
- Do not use "Print to PDF" or screenshot-only captures; the extractor needs the real markup (JSON-LD / embedded JSON / CSS selectors).
- Keep the browser at the plain public URL, not a `?gclid=…` / `utm_*` advertisement URL.
- Optional but useful: also save each source's `robots.txt` result.

Naming suggestion:

```
probe-samples/jobstreet/list-software-engineer-kuala-lumpur.html
probe-samples/jobstreet/detail-<external-id-or-title-slug>.html
probe-samples/indeed/list-software-engineer-kuala-lumpur-page1.html
probe-samples/indeed/detail-<jk-or-title-slug>.html
```

## What happens next

1. The pages become read-only test fixtures; automated tests read them from disk and never touch the network.
2. I derive the versioned JSON templates (listing selectors, detail field strategies with the required fallback order, pagination, URL cleanup) from the actual saved markup.
3. `TemplateDrivenExtractor`, template health checks, block detection, keyword extraction, the persistence wiring, and SQLite/PostgreSQL migrations are implemented and tested against those fixtures.
4. The live adapter remains disabled until an approved access route exists; the template/version and health thresholds are ready for that day.

The files may contain third-party contact details from job ads; they are public postings, but only add pages you are comfortable keeping in the repository.
