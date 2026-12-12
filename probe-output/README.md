# Probe output

This directory holds the raw evidence and reports from the JobPilot source probes for
JobStreet Malaysia and Indeed Malaysia (probe date 2026-12-09) and the Phase 2G direct-source probe of Hiredly, Ricebowl, MauKerja and MYFutureJobs (2026-12-12, `hiredly/`, `ricebowl/`, `maukerja/`, `myfuturejobs/`). See
[`probe-summary.md`](probe-summary.md) for the combined result and
[`jobstreet/probe-report.md`](jobstreet/probe-report.md) /
[`indeed/probe-report.md`](indeed/probe-report.md) for the per-source analysis.

## Layout

```
probe-output/
  {source}/
    probe-report.md          # per-source feasibility report
    requests.jsonl           # append-only log of every recorded request
    robots.txt               # source policy fetched during the probe (Indeed only; JobStreet robots.txt is 403)
    round-01/
      001-<url-slug>.html    # raw response body (byte-for-byte)
      001-<url-slug>.json    # request URL, status code, headers, block signals, timing
      summary.json           # all requests in the round
    round-02/ ...
    round-03/ ...            # .NET 10 HttpClient confirmation
    round-04/ ...            # later single-request block-persistence re-check
```

The HTML samples are Cloudflare challenge pages, not job pages; they are kept as evidence of
the block and can be reused as fixtures for the future "block detection" tests.

## Reproduce

```powershell
# PowerShell transport (.NET Framework); reads one URL per line, stops on the first block
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/probe/Invoke-Probe.ps1 `
  -Source jobstreet -Round 4 -UrlFile tools/probe/urls/jobstreet-round01.txt -MinDelaySec 4 -MaxDelaySec 6

# .NET 10 transport (same family as the production adapter)
dotnet run --file tools/probe/HttpProbe.cs -- jobstreet probe-output/jobstreet/round-04 https://my.jobstreet.com/jobs
```

Both tools issue one request at a time, wait a randomized 4–6 s between requests, and stop the
run on HTTP 403/429 or a challenge/captcha/login page. Never run them in parallel for one domain.
