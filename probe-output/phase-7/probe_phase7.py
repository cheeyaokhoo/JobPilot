#!/usr/bin/env python3
"""JobPilot Phase 7 DeepSeek research feasibility probe (isolated, no production integration).

Reads the existing DeepSeek:ApiKey from the JobPilot.API .NET User Secrets file at runtime.
The key is never printed, logged, or written to disk. API responses are sanitized: raw page
text, encrypted search/page blobs, signatures, and credentials are not stored.

Outputs are written under probe-output/phase-7/round-01/ (git-ignored by the repository rules
for round-* raw artifacts). No production source, configuration, database, or credential is changed.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import ssl
import sys
import time
import unicodedata
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
OUT = BASE_DIR / "round-01"
PROMPT_DIR = BASE_DIR / "prompts"
COMPANIES_FILE = BASE_DIR / "companies.json"
FETCH_TARGETS_FILE = BASE_DIR / "fetch-targets.json"
USER_SECRETS = (
    Path(os.environ.get("APPDATA", ""))
    / "Microsoft"
    / "UserSecrets"
    / "5751e3da-670b-44b7-967d-ee9ea07326ef"
    / "secrets.json"
)

CHAT_URL = "https://api.deepseek.com/chat/completions"
SEARCH_URL = "https://api.deepseek.com/v1/tools/search"
FETCH_URL = "https://api.deepseek.com/v1/tools/fetch"
MODELS_URL = "https://api.deepseek.com/models"
BALANCE_URL = "https://api.deepseek.com/user/balance"
MODEL = "deepseek-flash"
MAX_RESPONSE_BYTES = 512 * 1024
MAX_FETCH_CHARS = 8000

# Prices per 1M tokens, official Models & Pricing page, fetched 2026-12-16.
# deepseek-flash: cache hit, cache miss, output.
PRICES = {
    "offpeak": {"hit": 0.003, "miss": 0.15, "out": 0.60},
    "peak": {"hit": 0.006, "miss": 0.30, "out": 1.20},
}
SEARCH_FETCH_PER_SUCCESS = 0.75 / 1000.0


def load_api_key() -> str:
    if not USER_SECRETS.exists():
        raise SystemExit("DeepSeek User Secrets file not found; no API call made.")
    try:
        data = json.loads(USER_SECRETS.read_text(encoding="utf-8-sig"))
    except Exception as exc:  # do not print path contents
        raise SystemExit(f"Could not parse User Secrets: {type(exc).__name__}")
    key = str(data.get("DeepSeek:ApiKey") or "")
    if not key or len(key) > 512 or any(ord(ch) < 33 or ord(ch) > 126 for ch in key):
        raise SystemExit("DeepSeek:ApiKey is absent or invalid; no API call made.")
    return key


API_KEY = load_api_key()


def redact(text: str) -> str:
    return (text or "").replace(API_KEY, "[REDACTED]")


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z")


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):  # noqa: N802
        return None


SSL_CONTEXT = ssl.create_default_context()
OPENER = urllib.request.build_opener(
    NoRedirect(), urllib.request.HTTPSHandler(context=SSL_CONTEXT)
)


def append_log(entry: dict) -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    entry = {"timestampUtc": utc_now(), **entry}
    with (OUT / "log.jsonl").open("a", encoding="utf-8") as handle:
        handle.write(json.dumps(entry, ensure_ascii=False) + "\n")


def request_json(method: str, url: str, payload: dict | None = None, timeout: int = 60) -> dict:
    headers = {
        "Authorization": "Bearer " + API_KEY,
        "Accept": "application/json",
        "User-Agent": "JobPilot-Phase7-Probe/0.1",
    }
    body = None
    if payload is not None:
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(url, data=body, headers=headers, method=method)
    start = time.monotonic()
    try:
        with OPENER.open(req, timeout=timeout) as response:
            raw = response.read(MAX_RESPONSE_BYTES + 1)
            status = response.status
    except urllib.error.HTTPError as exc:
        raw = exc.read(MAX_RESPONSE_BYTES + 1)
        status = exc.code
    except Exception as exc:  # network / timeout / TLS
        elapsed_ms = int((time.monotonic() - start) * 1000)
        return {
            "status": None,
            "error": redact(f"{type(exc).__name__}: {exc}"),
            "elapsedMs": elapsed_ms,
            "requestBytes": len(body) if body else 0,
        }
    elapsed_ms = int((time.monotonic() - start) * 1000)
    oversized = len(raw) > MAX_RESPONSE_BYTES
    if oversized:
        raw = raw[:MAX_RESPONSE_BYTES]
    text = raw.decode("utf-8", "replace").lstrip("\ufeff \t\r\n")
    return {
        "status": status,
        "text": redact(text),
        "elapsedMs": elapsed_ms,
        "requestBytes": len(body) if body else 0,
        "responseBytes": len(raw),
        "oversized": oversized,
    }


def write_json(path: Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def read_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8"))


def load_companies() -> dict:
    return read_json(COMPANIES_FILE)


def load_system_prompt() -> str:
    return (PROMPT_DIR / "prompt-system.txt").read_text(encoding="utf-8")


def load_user_template(name: str) -> str:
    return (PROMPT_DIR / name).read_text(encoding="utf-8")


def company_by_slug(slug: str) -> dict:
    data = load_companies()
    for company in data["companies"]:
        if company["slug"] == slug:
            company = dict(company)
            company["asOf"] = data["asOf"]
            return company
    raise SystemExit(f"Unknown company slug: {slug}")


def build_messages(system: str, user: str) -> list[dict]:
    return [
        {"role": "system", "content": system},
        {"role": "user", "content": user},
    ]


def command_preflight(args) -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    result = {"generatedAtUtc": utc_now(), "modelRequested": MODEL}
    for name, url in (("models", MODELS_URL), ("balance", BALANCE_URL)):
        res = request_json("GET", url, timeout=30)
        entry = {
            "call": "preflight-" + name,
            "endpoint": url,
            "status": res.get("status"),
            "elapsedMs": res.get("elapsedMs"),
            "error": res.get("error"),
        }
        if res.get("status") == 200:
            try:
                parsed = json.loads(res["text"])
                if name == "models":
                    ids = [m.get("id") for m in parsed.get("data", []) if isinstance(m, dict)]
                    entry["modelIds"] = ids
                    result["modelIds"] = ids
                else:
                    entry["isAvailable"] = parsed.get("is_available")
                    result["balanceAvailable"] = parsed.get("is_available")
                    # Do not persist balance amounts.
            except json.JSONDecodeError:
                entry["parseError"] = True
        append_log(entry)
        if res.get("status") not in (200,):
            write_json(OUT / "preflight.json", result)
            raise SystemExit(
                f"Preflight {name} failed with HTTP {res.get('status')}; no paid request dispatched."
            )
    write_json(OUT / "preflight.json", result)
    print(f"Preflight OK. Model IDs: {result.get('modelIds')}; balance available: {result.get('balanceAvailable')}")


def command_compat(args) -> None:
    path = OUT / "compat.json"
    if path.exists() and not args.force:
        print("compat.json exists; skipping (use --force to rerun).")
        return
    payload = {
        "model": MODEL,
        "thinking": {"type": "disabled"},
        "max_tokens": 200,
        "response_format": {"type": "json_object"},
        "tools": [{"type": "deepseek_web_search"}],
        "messages": build_messages(
            "Return only JSON.",
            'Return {"ok": true}. Do not use any tools.',
        ),
    }
    res = request_json("POST", CHAT_URL, payload, timeout=120)
    record = {
        "generatedAtUtc": utc_now(),
        "endpoint": CHAT_URL,
        "model": MODEL,
        "status": res.get("status"),
        "elapsedMs": res.get("elapsedMs"),
        "requestBytes": res.get("requestBytes"),
        "responseBytes": res.get("responseBytes"),
        "error": res.get("error"),
        "content": None,
        "usage": None,
        "finishReason": None,
        "errorMessage": None,
    }
    if res.get("status") == 200 and res.get("text"):
        try:
            body = json.loads(res["text"])
            if body.get("error"):
                record["errorMessage"] = redact(str(body["error"]))
            else:
                choice = (body.get("choices") or [{}])[0]
                message = choice.get("message") or {}
                record["content"] = message.get("content")
                record["finishReason"] = choice.get("finish_reason")
                record["usage"] = body.get("usage")
                record["apiModel"] = body.get("model")
        except json.JSONDecodeError:
            record["parseError"] = True
    elif res.get("status") not in (None,):
        try:
            body = json.loads(res.get("text") or "{}")
            record["errorMessage"] = redact(str(body.get("error") or body))
        except json.JSONDecodeError:
            record["errorMessage"] = redact((res.get("text") or "")[:1000])
    record["jsonModeWithWebToolsAccepted"] = record["status"] == 200 and not record.get("errorMessage")
    write_json(path, record)
    append_log(
        {
            "call": "compat",
            "endpoint": CHAT_URL,
            "status": record["status"],
            "elapsedMs": record["elapsedMs"],
            "usage": record["usage"],
            "error": record.get("error") or record.get("errorMessage"),
            "jsonModeWithWebToolsAccepted": record["jsonModeWithWebToolsAccepted"],
        }
    )
    print(
        "Compatibility probe: HTTP "
        f"{record['status']}; JSON mode + web tools accepted={record['jsonModeWithWebToolsAccepted']}; "
        f"error={record.get('errorMessage') or record.get('error')}"
    )


def classify_source(url: str) -> str:
    parsed = urllib.parse.urlsplit(url)
    host = (parsed.hostname or "").lower()
    path = (parsed.path or "").lower()
    if any(h in host for h in ("jobstreet.", "jobsdb.", "glassdoor.", "indeed.")):
        if "interview" in path or "/interview" in path:
            return "CandidateReview"
        if "/reviews" in path or path.endswith("/reviews") or "/cmp/" in path:
            return "EmployeeReview"
        return "JobPosting"
    if any(h in host for h in ("kpjhealth.com.my", "stampedesolution.com", "bjak.my")):
        return "OfficialCompany"
    if "listedcompany.com" in host or "bursamalaysia" in host:
        return "AnnualReport" if "annual" in path or "ar." in path or "report" in path else "Regulatory"
    if any(
        h in host
        for h in (
            "thestar.com.my",
            "bernama.com",
            "theedgemalaysia.com",
            "malaymail.com",
            "freemalaysiatoday.com",
            "nst.com.my",
            "thesundaily.my",
            "news.",
            "reuters.com",
            "bloomberg.com",
        )
    ):
        return "News"
    if "jobstore.com" in host and "/reviews" in path:
        return "EmployeeReview"
    if any(h in host for h in ("reddit.com", "lowyat.net")):
        return "Community"
    if any(
        h in host
        for h in (
            "ricebowl.my",
            "maukerja.my",
            "hiredly.com",
            "jobleads.com",
            "foundit.",
            "swooped.co",
            "simplify.jobs",
            "jobstore.com",
            "ashbyhq.com",
            "jobsdb.com",
            "jobstreet.",
            "indeed.",
        )
    ):
        return "JobPosting"
    return "Other"


def normalize_url_for_dedupe(url: str) -> str:
    parsed = urllib.parse.urlsplit(url)
    host = (parsed.hostname or "").lower()
    path = (parsed.path or "").rstrip("/")
    return f"{parsed.scheme.lower()}://{host}{path}"


def host_of(url: str) -> str:
    return (urllib.parse.urlsplit(url).hostname or "").lower()


def date_only(value) -> str | None:
    if not value:
        return None
    text = str(value)
    match = re.match(r"^\d{4}-\d{2}-\d{2}", text)
    return match.group(0) if match else None


def clean_text(value) -> str:
    if value is None:
        return ""
    text = unicodedata.normalize("NFKC", str(value))
    text = re.sub(r"\s+", " ", text).strip()
    return text


def command_search(args) -> None:
    data = load_companies()
    search_dir = OUT / "search"
    stop = False
    for company in data["companies"]:
        if args.slug and company["slug"] != args.slug:
            continue
        company_path = search_dir / f"{company['slug']}.json"
        if company_path.exists() and not args.force:
            print(f"search/{company['slug']}.json exists; skipping.")
            continue
        company_record = {
            "company": company["name"],
            "slug": company["slug"],
            "region": company["region"],
            "retrievedAtUtc": utc_now(),
            "queries": [],
        }
        for query in company["queries"]:
            payload = {
                "query": query["query"],
                "count": 8,
                "ori_question": query["oriQuestion"],
                "need_content": False,
            }
            res = request_json("POST", SEARCH_URL, payload, timeout=45)
            query_record = {
                "purpose": query["purpose"],
                "query": query["query"],
                "status": res.get("status"),
                "elapsedMs": res.get("elapsedMs"),
                "results": [],
                "error": res.get("error"),
            }
            if res.get("status") == 200 and res.get("text"):
                try:
                    body = json.loads(res["text"])
                    for item in body.get("results", []) or []:
                        query_record["results"].append(
                            {
                                "rerankScore": item.get("rerank_score"),
                                "title": clean_text(item.get("title")),
                                "url": item.get("url"),
                                "snippet": clean_text(item.get("snippet")),
                                "summary": clean_text(item.get("summary")),
                                "siteName": item.get("site_name"),
                                "date": item.get("date"),
                                "authority": item.get("authority"),
                                "contentLength": len(item.get("content") or ""),
                            }
                        )
                except json.JSONDecodeError:
                    query_record["parseError"] = True
                query_record["billableSuccess"] = bool(query_record["results"])
                append_log(
                    {
                        "call": "search",
                        "company": company["slug"],
                        "purpose": query["purpose"],
                        "endpoint": SEARCH_URL,
                        "status": res.get("status"),
                        "elapsedMs": res.get("elapsedMs"),
                        "requestBytes": res.get("requestBytes"),
                        "responseBytes": res.get("responseBytes"),
                        "billableSuccess": bool(query_record["results"]),
                        "resultCount": len(query_record["results"]),
                    }
                )
            else:
                query_record["billableSuccess"] = False
                try:
                    body = json.loads(res.get("text") or "{}")
                    query_record["errorMessage"] = redact(str(body.get("error") or body))
                except json.JSONDecodeError:
                    query_record["errorMessage"] = redact((res.get("text") or "")[:1000])
                append_log(
                    {
                        "call": "search",
                        "company": company["slug"],
                        "purpose": query["purpose"],
                        "endpoint": SEARCH_URL,
                        "status": res.get("status"),
                        "elapsedMs": res.get("elapsedMs"),
                        "error": query_record.get("error") or query_record.get("errorMessage"),
                    }
                )
            company_record["queries"].append(query_record)
            print(
                f"search {company['slug']} [{query['purpose']}]: HTTP {query_record['status']}, "
                f"{len(query_record['results'])} results, {query_record['elapsedMs']} ms"
            )
            if query_record["status"] != 200:
                stop = True
                break
        write_json(company_path, company_record)
        if stop:
            print("Stopping search phase after non-200 response; no retries.")
            break
    if stop:
        raise SystemExit(1)


def command_fetch(args) -> None:
    targets = read_json(FETCH_TARGETS_FILE)["targets"]
    fetch_dir = OUT / "fetch"
    stop = False
    for slug, urls in targets.items():
        if args.slug and slug != args.slug:
            continue
        for index, url in enumerate(urls, start=1):
            path = fetch_dir / f"{slug}-{index}.json"
            if path.exists() and not args.force:
                print(f"{path.name} exists; skipping.")
                continue
            parsed = urllib.parse.urlsplit(url)
            if parsed.scheme != "https" or not parsed.hostname or parsed.username or parsed.password:
                raise SystemExit(f"Refusing non-HTTPS or userinfo fetch target: {url}")
            res = request_json("POST", FETCH_URL, {"url": url}, timeout=90)
            record = {
                "company": slug,
                "url": url,
                "status": res.get("status"),
                "elapsedMs": res.get("elapsedMs"),
                "fetchedAtUtc": utc_now(),
                "title": None,
                "content": None,
                "contentLength": 0,
                "error": res.get("error"),
            }
            if res.get("status") == 200 and res.get("text"):
                try:
                    body = json.loads(res["text"])
                    content = str(body.get("content") or "")
                    record["title"] = clean_text(body.get("title"))
                    record["contentLength"] = len(content)
                    record["content"] = content[:MAX_FETCH_CHARS]
                except json.JSONDecodeError:
                    record["parseError"] = True
            else:
                try:
                    body = json.loads(res.get("text") or "{}")
                    record["errorMessage"] = redact(str(body.get("error") or body))
                except json.JSONDecodeError:
                    record["errorMessage"] = redact((res.get("text") or "")[:1000])
            write_json(path, record)
            append_log(
                {
                    "call": "fetch",
                    "company": slug,
                    "url": url,
                    "endpoint": FETCH_URL,
                    "status": record["status"],
                    "elapsedMs": record["elapsedMs"],
                    "billableSuccess": record["status"] == 200 and bool(record.get("content")),
                    "contentLength": record.get("contentLength"),
                    "error": record.get("error") or record.get("errorMessage"),
                }
            )
            print(f"fetch {slug} #{index}: HTTP {record['status']}, {record.get('contentLength')} chars, {record['elapsedMs']} ms")
            if record["status"] in (401, 402, 429) or (record["status"] and record["status"] >= 500):
                stop = True
                break
        if stop:
            print("Stopping fetch phase after auth/billing/rate/server error; no retries.")
            break
    if stop:
        raise SystemExit(1)


def sanitize_search_source(result: dict, source_type: str) -> dict:
    content = ""
    summary = (result.get("summary") or "").strip()
    snippet = (result.get("snippet") or "").strip()
    if summary:
        content += "Search summary: " + summary[:1000] + ("..." if len(summary) > 1000 else "")
    if snippet:
        content += ("\n" if content else "") + "Snippet: " + snippet[:250] + ("..." if len(snippet) > 250 else "")
    return {
        "id": None,
        "url": result["url"],
        "title": result.get("title") or host_of(result["url"]),
        "publisher": result.get("siteName") or host_of(result["url"]),
        "publishedAt": date_only(result.get("date")),
        "sourceType": source_type,
        "retrieval": "SearchSummary" if result.get("summary") else "SearchSnippet",
        "content": content,
    }


def build_evidence(company: dict) -> dict:
    search_path = OUT / "search" / f"{company['slug']}.json"
    if not search_path.exists():
        raise SystemExit(f"Search results missing for {company['slug']}; run search first.")
    search = read_json(search_path)
    selected: list[dict] = []
    seen_keys: set[str] = set()
    for query in search["queries"]:
        for result in query["results"][:4]:
            url = result.get("url") or ""
            if not url.lower().startswith(("http://", "https://")):
                continue
            if "linkedin.com" in host_of(url):
                continue  # Approved scope excludes LinkedIn.
            key = normalize_url_for_dedupe(url)
            if key in seen_keys:
                continue
            if not (result.get("summary") or result.get("snippet")):
                continue
            seen_keys.add(key)
            selected.append(sanitize_search_source(result, classify_source(url)))
    # Add or upgrade fetched public pages. Only allowlisted targets are fetched by this probe.
    fetched_dir = OUT / "fetch"
    for path in sorted(fetched_dir.glob(f"{company['slug']}-*.json")) if fetched_dir.exists() else []:
        fetch = read_json(path)
        if fetch.get("status") != 200 or not fetch.get("content"):
            continue
        key = normalize_url_for_dedupe(fetch["url"])
        if key in seen_keys:
            for source in selected:
                if normalize_url_for_dedupe(source["url"]) == key:
                    source["title"] = fetch.get("title") or source["title"]
                    source["publisher"] = "Stampede Solution Sdn Bhd"
                    source["sourceType"] = "OfficialCompany"
                    source["retrieval"] = "FetchedPage"
                    source["content"] = fetch["content"]
                    break
        else:
            seen_keys.add(key)
            selected.append(
                {
                    "id": None,
                    "url": fetch["url"],
                    "title": fetch.get("title") or host_of(fetch["url"]),
                    "publisher": "Stampede Solution Sdn Bhd",
                    "publishedAt": None,
                    "sourceType": "OfficialCompany",
                    "retrieval": "FetchedPage",
                    "content": fetch["content"],
                }
            )
    for index, source in enumerate(selected[:20], start=1):
        source["id"] = f"S{index}"
    packet = {
        "companyName": company["name"],
        "region": company["region"],
        "asOf": company["asOf"],
        "sources": selected[:20],
    }
    write_json(OUT / "evidence" / f"{company['slug']}.json", packet)
    return packet


def command_analyze(args) -> None:
    companies = load_companies()["companies"]
    system = load_system_prompt()
    template = load_user_template("prompt-user-option-b.txt")
    stop = False
    for company in companies:
        if args.slug and company["slug"] != args.slug:
            continue
        tag = getattr(args, "tag", "") or ""
        out_path = OUT / "model" / f"option-b-{company['slug']}{tag}.json"
        if out_path.exists() and not args.force:
            print(f"{out_path.name} exists; skipping.")
            continue
        company = company_by_slug(company["slug"])
        packet = build_evidence(company)
        user = (
            template.replace("{{COMPANY}}", company["name"])
            .replace("{{REGION}}", company["region"])
            .replace("{{AS_OF}}", company["asOf"])
            .replace("{{EVIDENCE_JSON}}", json.dumps(packet, ensure_ascii=False, separators=(",", ":")))
        )
        payload = {
            "model": MODEL,
            "thinking": {"type": "disabled"},
            "temperature": 0.2,
            "max_tokens": getattr(args, "max_tokens", 3000),
            "response_format": {"type": "json_object"},
            "messages": build_messages(system, user),
        }
        res = request_json("POST", CHAT_URL, payload, timeout=180)
        record = {
            "mode": "option-b",
            "company": company["name"],
            "slug": company["slug"],
            "model": MODEL,
            "endpoint": CHAT_URL,
            "dispatchedAtUtc": utc_now(),
            "status": res.get("status"),
            "elapsedMs": res.get("elapsedMs"),
            "requestBytes": res.get("requestBytes"),
            "responseBytes": res.get("responseBytes"),
            "error": res.get("error"),
            "maxTokens": getattr(args, "max_tokens", 3000),
            "temperature": 0.2,
            "finishReason": None,
            "content": None,
            "usage": None,
            "apiModel": None,
            "errorMessage": None,
        }
        if res.get("status") == 200 and res.get("text"):
            try:
                body = json.loads(res["text"])
                if body.get("error"):
                    record["errorMessage"] = redact(str(body["error"]))
                else:
                    choice = (body.get("choices") or [{}])[0]
                    message = choice.get("message") or {}
                    record["finishReason"] = choice.get("finish_reason")
                    record["content"] = message.get("content")
                    record["usage"] = body.get("usage")
                    record["apiModel"] = body.get("model")
            except json.JSONDecodeError:
                record["parseError"] = True
                record["responseSnippet"] = redact((res.get("text") or "")[:500])
        elif res.get("status") not in (None,):
            try:
                body = json.loads(res.get("text") or "{}")
                record["errorMessage"] = redact(str(body.get("error") or body))
            except json.JSONDecodeError:
                record["errorMessage"] = redact((res.get("text") or "")[:1000])
        if record.get("content"):
            record["validation"] = validate_output(
                record["content"], mode="option-b", evidence=packet
            )
            write_json(OUT / "validation" / f"option-b-{company['slug']}{tag}.json", record["validation"])
        write_json(out_path, record)
        append_log(
            {
                "call": "model-option-b",
                "company": company["slug"],
                "endpoint": CHAT_URL,
                "status": record["status"],
                "elapsedMs": record["elapsedMs"],
                "usage": record["usage"],
                "finishReason": record["finishReason"],
                "error": record.get("error") or record.get("errorMessage"),
            }
        )
        print(
            f"analyze {company['slug']}: HTTP {record['status']}, finish={record['finishReason']}, "
            f"usage={record['usage']}, validation={record.get('validation', {}).get('summary')}"
        )
        if record["status"] != 200 or record.get("errorMessage"):
            stop = True
            break
    if stop:
        raise SystemExit(1)


def sanitize_native_call(call: dict) -> dict:
    cleaned = {
        "index": call.get("index"),
        "id": call.get("id"),
        "type": call.get("type"),
        "kind": call.get("kind"),
        "action": call.get("action"),
        "status": call.get("status"),
        "error": call.get("error"),
        "page": call.get("page"),
    }
    if call.get("sources"):
        cleaned["sources"] = [
            {
                "title": item.get("title"),
                "url": item.get("url"),
                "snippet": item.get("snippet"),
                "site_name": item.get("site_name"),
                "published_at": item.get("published_at"),
                "page_age": item.get("page_age"),
            }
            for item in call["sources"]
            if isinstance(item, dict)
        ]
    return cleaned


def sanitize_native_response(body: dict) -> dict:
    choice = (body.get("choices") or [{}])[0]
    message = choice.get("message") or {}
    steps = []
    for step in message.get("server_tool_calls") or []:
        if not isinstance(step, dict):
            continue
        steps.append(
            {
                "index": step.get("index"),
                "calls": [sanitize_native_call(call) for call in step.get("calls") or [] if isinstance(call, dict)],
            }
        )
    return {
        "apiModel": body.get("model"),
        "responseId": body.get("id"),
        "finishReason": choice.get("finish_reason"),
        "content": message.get("content"),
        "annotations": message.get("annotations"),
        "serverToolCalls": steps,
        "usage": body.get("usage"),
    }


def observed_native_sources(record: dict) -> dict:
    observed = {}
    for step in record.get("serverToolCalls") or []:
        for call in step.get("calls") or []:
            if call.get("page") and call["page"].get("url"):
                observed[normalize_url_for_dedupe(call["page"]["url"])] = call["page"]
            for item in call.get("sources") or []:
                if item.get("url"):
                    observed[normalize_url_for_dedupe(item["url"])] = item
    for annotation in record.get("annotations") or []:
        if not isinstance(annotation, dict):
            continue
        citation = annotation.get("url_citation") or {}
        if citation.get("url"):
            observed[normalize_url_for_dedupe(citation["url"])] = citation
    return observed


def native_call(slug: str, mode: str, args) -> None:
    company = company_by_slug(slug)
    system = load_system_prompt()
    compat_path = OUT / "compat.json"
    json_mode = False
    if compat_path.exists():
        json_mode = bool(read_json(compat_path).get("jsonModeWithWebToolsAccepted"))
    out_path = OUT / "model" / f"{mode}-{slug}.json"
    if out_path.exists() and not args.force:
        print(f"{out_path.name} exists; skipping.")
        return
    if mode == "native-search":
        template = load_user_template("prompt-user-native-search.txt")
        tools = [{"type": "deepseek_web_search"}]
        user = (
            template.replace("{{COMPANY}}", company["name"])
            .replace("{{REGION}}", company["region"])
            .replace("{{AS_OF}}", company["asOf"])
        )
        native_mode = "native-search"
    elif mode == "native-read":
        targets = read_json(FETCH_TARGETS_FILE)["targets"]
        urls = targets.get(slug) or []
        if not urls:
            raise SystemExit(f"No approved read targets for {slug}.")
        template = load_user_template("prompt-user-native-read.txt")
        tools = [{"type": "deepseek_read_url"}]
        user = (
            template.replace("{{COMPANY}}", company["name"])
            .replace("{{REGION}}", company["region"])
            .replace("{{AS_OF}}", company["asOf"])
            .replace("{{URLS}}", "\n".join(f"- {url}" for url in urls))
        )
        native_mode = "native-read"
    else:
        raise SystemExit("Unknown native mode")
    payload = {
        "model": MODEL,
        "thinking": {"type": "disabled"},
        "max_tokens": 3000,
        "tools": tools,
        "messages": build_messages(system, user),
    }
    if json_mode:
        payload["response_format"] = {"type": "json_object"}
    res = request_json("POST", CHAT_URL, payload, timeout=180)
    record = {
        "mode": native_mode,
        "company": company["name"],
        "slug": slug,
        "model": MODEL,
        "endpoint": CHAT_URL,
        "dispatchedAtUtc": utc_now(),
        "status": res.get("status"),
        "elapsedMs": res.get("elapsedMs"),
        "requestBytes": res.get("requestBytes"),
        "responseBytes": res.get("responseBytes"),
        "error": res.get("error"),
        "jsonModeRequested": json_mode,
        "finishReason": None,
        "content": None,
        "annotations": None,
        "serverToolCalls": [],
        "usage": None,
        "apiModel": None,
        "errorMessage": None,
    }
    if res.get("status") == 200 and res.get("text"):
        try:
            body = json.loads(res["text"])
            if body.get("error"):
                record["errorMessage"] = redact(str(body["error"]))
            else:
                sanitized = sanitize_native_response(body)
                record.update(sanitized)
        except json.JSONDecodeError:
            record["parseError"] = True
            record["responseSnippet"] = redact((res.get("text") or "")[:500])
    elif res.get("status") not in (None,):
        try:
            body = json.loads(res.get("text") or "{}")
            record["errorMessage"] = redact(str(body.get("error") or body))
        except json.JSONDecodeError:
            record["errorMessage"] = redact((res.get("text") or "")[:1000])
    if record.get("content"):
        record["validation"] = validate_output(
            record["content"], mode=native_mode, native_record=record
        )
        write_json(OUT / "validation" / f"{native_mode}-{slug}.json", record["validation"])
    write_json(out_path, record)
    append_log(
        {
            "call": "model-" + native_mode,
            "company": slug,
            "endpoint": CHAT_URL,
            "status": record["status"],
            "elapsedMs": record["elapsedMs"],
            "usage": record["usage"],
            "finishReason": record["finishReason"],
            "error": record.get("error") or record.get("errorMessage"),
        }
    )
    print(
        f"{native_mode} {slug}: HTTP {record['status']}, finish={record['finishReason']}, "
        f"usage={record['usage']}, validation={record.get('validation', {}).get('summary')}"
    )
    if record["status"] != 200 or record.get("errorMessage"):
        raise SystemExit(1)


def normalize_quote(value: str) -> str:
    text = unicodedata.normalize("NFKC", value or "")
    text = text.replace("’", "'").replace("‘", "'").replace("“", '"').replace("”", '"')
    text = re.sub(r"\s+", " ", text).strip().lower()
    return text


def quote_in_text(quote: str, text: str) -> tuple[bool, bool]:
    """Return (found, found_after_ellipsis_or_case_fallback)."""
    if not quote or not text:
        return False, False
    q = normalize_quote(quote)
    t = normalize_quote(text)
    if q in t:
        return True, False
    if "…" in quote or "..." in quote:
        parts = [p.strip() for p in re.split(r"…|\.\.\.", quote) if len(p.strip()) >= 12]
        if parts and all(normalize_quote(p) in t for p in parts):
            return True, True
    return False, False


def validate_output(content: str, mode: str, evidence: dict | None = None, native_record: dict | None = None) -> dict:
    issues: list[dict] = []
    counts = {
        "invalidSourceRefs": 0,
        "unobservedSources": 0,
        "quoteNotFound": 0,
        "quoteUnverifiable": 0,
        "verifiedFactWeak": 0,
        "metadataMismatch": 0,
        "duplicateSources": 0,
        "schemaIssues": 0,
        "identityIssues": 0,
    }

    def issue(severity: str, code: str, path: str, detail: str) -> None:
        issues.append({"severity": severity, "code": code, "path": path, "detail": detail[:400]})

    raw = (content or "").strip()
    fenced = False
    if raw.startswith("```"):
        fenced = True
        raw = re.sub(r"^```(?:json)?\s*", "", raw, flags=re.I)
        raw = re.sub(r"\s*```$", "", raw)
    try:
        parsed = json.loads(raw)
    except json.JSONDecodeError as exc:
        return {
            "mode": mode,
            "jsonParsed": False,
            "jsonParsedAfterFenceStrip": False,
            "fenced": fenced,
            "parseError": str(exc)[:300],
            "summary": "JSON invalid",
            "issues": [{"severity": "error", "code": "InvalidJson", "path": "$", "detail": str(exc)[:300]}],
            "counts": counts,
        }
    if not isinstance(parsed, dict):
        return {
            "mode": mode,
            "jsonParsed": True,
            "summary": "Root is not an object",
            "issues": [{"severity": "error", "code": "RootType", "path": "$", "detail": "Root must be an object"}],
            "counts": counts,
        }

    top_keys = {"schemaVersion", "company", "researchOutcome", "summary", "claims", "sources", "limitations"}
    company_keys = {"resolvedName", "legalName", "registrationNo", "website", "country", "industry", "identityStatus", "identitySourceIds"}
    claim_keys = {"id", "category", "type", "text", "sourceIds", "evidence", "reviewBasis", "scope"}
    evidence_keys = {"sourceId", "quote"}
    source_keys = {"id", "url", "title", "publisher", "publishedAt", "sourceType", "retrieval"}

    def schema_issue(path: str, detail: str) -> None:
        counts["schemaIssues"] += 1
        issue("error", "Schema", path, detail)

    if set(parsed) != top_keys:
        schema_issue("$", f"Unexpected/missing top-level keys: {sorted(set(parsed) ^ top_keys)}")
    if parsed.get("schemaVersion") != 1:
        schema_issue("$.schemaVersion", "schemaVersion must be 1")
    company = parsed.get("company")
    if not isinstance(company, dict):
        schema_issue("$.company", "company must be an object")
        company = {}
    elif set(company) != company_keys:
        schema_issue("$.company", f"Unexpected/missing keys: {sorted(set(company) ^ company_keys)}")
    for key in company_keys - set(company):
        company.setdefault(key, None)
    if company.get("identityStatus") not in {"Confirmed", "Likely", "Unconfirmed", "Ambiguous", "Mismatch"}:
        schema_issue("$.company.identityStatus", "Invalid identityStatus")
    if parsed.get("researchOutcome") not in {"Completed", "LimitedInformation", "NoUsefulInformation"}:
        schema_issue("$.researchOutcome", "Invalid researchOutcome")
    if not isinstance(parsed.get("limitations"), list):
        schema_issue("$.limitations", "limitations must be an array")
    if parsed.get("summary") is not None and not isinstance(parsed.get("summary"), str):
        schema_issue("$.summary", "summary must be string or null")
    if isinstance(parsed.get("summary"), str) and len(parsed["summary"]) > 800:
        schema_issue("$.summary", "summary exceeds 800 characters")
    claims = parsed.get("claims")
    sources = parsed.get("sources")
    if not isinstance(claims, list):
        schema_issue("$.claims", "claims must be an array")
        claims = []
    if not isinstance(sources, list):
        schema_issue("$.sources", "sources must be an array")
        sources = []
    if len(claims) > 30:
        schema_issue("$.claims", "claims exceeds 30")
    if len(sources) > 20:
        schema_issue("$.sources", "sources exceeds 20")

    source_by_id: dict[str, dict] = {}
    source_urls: set[str] = set()
    for idx, source in enumerate(sources):
        path = f"$.sources[{idx}]"
        if not isinstance(source, dict):
            schema_issue(path, "source must be an object")
            continue
        if set(source) != source_keys:
            schema_issue(path, f"Unexpected/missing keys: {sorted(set(source) ^ source_keys)}")
        sid = source.get("id")
        if not isinstance(sid, str) or not re.fullmatch(r"S\d{1,2}", sid):
            schema_issue(path + ".id", "source id must match S1..S20")
            continue
        if sid in source_by_id:
            counts["duplicateSources"] += 1
            issue("error", "DuplicateSourceId", path + ".id", sid)
        source_by_id[sid] = source
        url = source.get("url")
        if not isinstance(url, str) or not url.lower().startswith(("http://", "https://")):
            schema_issue(path + ".url", "URL must be HTTP(S)")
            continue
        key = normalize_url_for_dedupe(url)
        if key in source_urls:
            counts["duplicateSources"] += 1
            issue("warning", "DuplicateSourceUrl", path + ".url", url)
        source_urls.add(key)
        if source.get("sourceType") not in {"OfficialCompany", "Regulatory", "AnnualReport", "News", "EmployeeReview", "CandidateReview", "Community", "JobPosting", "Other"}:
            schema_issue(path + ".sourceType", "Invalid sourceType")
        if source.get("retrieval") not in {"SearchSnippet", "SearchSummary", "SearchContent", "FetchedPage", "NativeSearchResult", "NativeReadPage"}:
            schema_issue(path + ".retrieval", "Invalid retrieval")
        if source.get("publishedAt") is not None and not isinstance(source.get("publishedAt"), str):
            schema_issue(path + ".publishedAt", "publishedAt must be string or null")

    packet_by_id: dict[str, dict] = {}
    if evidence:
        packet_by_id = {s["id"]: s for s in evidence.get("sources", [])}
        for sid, source in source_by_id.items():
            packet = packet_by_id.get(sid)
            if not packet:
                counts["unobservedSources"] += 1
                issue("error", "SourceNotInPacket", f"$.sources[{sid}]", "Source ID not in evidence packet")
                continue
            for field in ("url", "title", "publisher", "publishedAt", "sourceType", "retrieval"):
                if source.get(field) != packet.get(field):
                    counts["metadataMismatch"] += 1
                    issue("warning", "MetadataMismatch", f"$.sources[{sid}].{field}", f"model={source.get(field)!r} packet={packet.get(field)!r}")
        for sid in packet_by_id:
            if sid not in source_by_id:
                counts["metadataMismatch"] += 1
                issue("info", "PacketSourceOmitted", "$.sources", f"Packet source {sid} not in model output")
    native_observed: dict[str, dict] = {}
    if native_record is not None:
        native_observed = observed_native_sources(native_record)
        for sid, source in source_by_id.items():
            key = normalize_url_for_dedupe(source.get("url") or "")
            if key not in native_observed:
                counts["unobservedSources"] += 1
                issue("error", "SourceNotObserved", f"$.sources[{sid}]", "URL not observed in native tool results or citations")
        for key in native_observed:
            if key not in source_urls:
                issue("info", "ObservedSourceNotCited", "$.sources", key)

    identity = company.get("identityStatus")
    identity_refs = company.get("identitySourceIds")
    if not isinstance(identity_refs, list):
        schema_issue("$.company.identitySourceIds", "identitySourceIds must be an array")
        identity_refs = []
    for ref in identity_refs:
        if ref not in source_by_id:
            counts["invalidSourceRefs"] += 1
            issue("error", "InvalidIdentitySourceRef", "$.company.identitySourceIds", str(ref))
    if identity in {"Confirmed", "Likely"} and not identity_refs:
        counts["identityIssues"] += 1
        issue("error", "IdentityNeedsSources", "$.company.identitySourceIds", f"{identity} requires identitySourceIds")
    if identity == "Confirmed":
        primary = [
            source_by_id[r]
            for r in identity_refs
            if r in source_by_id
            and source_by_id[r].get("sourceType") in {"OfficialCompany", "Regulatory", "AnnualReport"}
            and source_by_id[r].get("retrieval") in {"FetchedPage", "SearchContent", "NativeReadPage"}
        ]
        if not primary:
            counts["identityIssues"] += 1
            issue("error", "IdentityNotRetrievedPrimary", "$.company.identityStatus", "Confirmed requires a retrieved primary source")
    if identity in {"Unconfirmed", "Ambiguous", "Mismatch"}:
        for field in ("legalName", "registrationNo", "website"):
            if company.get(field) not in (None, ""):
                counts["identityIssues"] += 1
                issue("warning", "UnconfirmedIdentityField", f"$.company.{field}", f"{identity} should not assert {field}")

    claim_ids: set[str] = set()
    for idx, claim in enumerate(claims):
        path = f"$.claims[{idx}]"
        if not isinstance(claim, dict):
            schema_issue(path, "claim must be an object")
            continue
        if set(claim) != claim_keys:
            schema_issue(path, f"Unexpected/missing keys: {sorted(set(claim) ^ claim_keys)}")
        cid = claim.get("id")
        if not isinstance(cid, str) or not re.fullmatch(r"C\d{1,2}", cid):
            schema_issue(path + ".id", "claim id must match C1..C30")
        elif cid in claim_ids:
            schema_issue(path + ".id", "duplicate claim id")
        else:
            claim_ids.add(cid)
        if claim.get("category") not in {
            "CompanyOverview", "EmployeeReviews", "WorkEnvironment", "Management", "SalaryBenefits",
            "WorkLifeBalance", "CareerDevelopment", "JobSecurity", "InterviewExperience",
            "TechnicalEnvironment", "BusinessDevelopments", "RecentNews", "PublicWorkplaceInformation",
        }:
            schema_issue(path + ".category", "Invalid category")
        ctype = claim.get("type")
        if ctype not in {"VerifiedFact", "ReportedClaim", "EmployeeOpinion", "CandidateOpinion", "AIInterpretation"}:
            schema_issue(path + ".type", "Invalid claim type")
        text = claim.get("text")
        if not isinstance(text, str) or not text.strip():
            schema_issue(path + ".text", "text must be non-empty string")
        elif len(text) > 500:
            schema_issue(path + ".text", "text exceeds 500 characters")
        refs = claim.get("sourceIds")
        if not isinstance(refs, list):
            schema_issue(path + ".sourceIds", "sourceIds must be an array")
            refs = []
        for ref in refs:
            if ref not in source_by_id:
                counts["invalidSourceRefs"] += 1
                issue("error", "InvalidClaimSourceRef", path + ".sourceIds", str(ref))
        ev = claim.get("evidence")
        if not isinstance(ev, list):
            schema_issue(path + ".evidence", "evidence must be an array")
            ev = []
        if len(ev) > 2:
            schema_issue(path + ".evidence", "evidence exceeds 2 items")
        for eidx, item in enumerate(ev):
            epath = f"{path}.evidence[{eidx}]"
            if not isinstance(item, dict):
                schema_issue(epath, "evidence item must be an object")
                continue
            if set(item) != evidence_keys:
                schema_issue(epath, f"Unexpected/missing keys: {sorted(set(item) ^ evidence_keys)}")
            esid = item.get("sourceId")
            quote = item.get("quote")
            if esid not in source_by_id:
                counts["invalidSourceRefs"] += 1
                issue("error", "InvalidEvidenceSourceRef", epath + ".sourceId", str(esid))
            if not isinstance(quote, str) or not quote.strip():
                schema_issue(epath + ".quote", "quote must be non-empty string")
                continue
            if len(quote) > 280:
                schema_issue(epath + ".quote", "quote exceeds 280 characters")
            if evidence and esid in packet_by_id:
                found, fallback = quote_in_text(quote, packet_by_id[esid].get("content") or "")
                if not found:
                    counts["quoteNotFound"] += 1
                    issue("error", "QuoteNotFound", epath + ".quote", quote)
                elif fallback:
                    issue("info", "QuoteEllipsisFallback", epath + ".quote", "Quote matches after ellipsis splitting")
            elif native_record is not None:
                observed = native_observed.get(normalize_url_for_dedupe(source_by_id.get(esid, {}).get("url") or ""), {})
                snippet = observed.get("snippet") or ""
                if snippet:
                    found, _ = quote_in_text(quote, snippet)
                    if not found:
                        counts["quoteUnverifiable"] += 1
                        issue("info", "QuoteNotInSnippet", epath + ".quote", "Quote not found in observed search snippet; page text is not exposed by native tools")
                else:
                    counts["quoteUnverifiable"] += 1
                    issue("info", "QuoteUnverifiable", epath + ".quote", "Native page text is encrypted/not exposed; quote could not be checked")
        if ctype in {"EmployeeOpinion", "CandidateOpinion"}:
            if claim.get("reviewBasis") not in {"SingleReview", "MultipleReviews", "AggregateSourceSummary"}:
                schema_issue(path + ".reviewBasis", "opinion requires reviewBasis")
            if not isinstance(claim.get("scope"), str) or not claim.get("scope", "").strip():
                schema_issue(path + ".scope", "opinion requires scope")
            opinion_sources = [source_by_id[r] for r in refs if r in source_by_id]
            if not any(s.get("sourceType") in {"EmployeeReview", "CandidateReview", "Community"} for s in opinion_sources):
                issue("warning", "OpinionSourceType", path + ".sourceIds", "No review/community source for opinion claim")
        if ctype == "EmployeeOpinion" and any(
            source_by_id[r].get("sourceType") == "CandidateReview" for r in refs if r in source_by_id
        ):
            issue("warning", "CandidateAsEmployee", path + ".type", "EmployeeOpinion cites a CandidateReview source")
        if ctype == "CandidateOpinion" and any(
            source_by_id[r].get("sourceType") == "EmployeeReview" for r in refs if r in source_by_id
        ):
            issue("warning", "EmployeeAsCandidate", path + ".type", "CandidateOpinion cites an EmployeeReview source")
        if ctype == "VerifiedFact":
            primary = [
                source_by_id[r]
                for r in refs
                if r in source_by_id
                and source_by_id[r].get("sourceType") in {"OfficialCompany", "Regulatory", "AnnualReport"}
                and source_by_id[r].get("retrieval") in {"FetchedPage", "SearchContent", "NativeReadPage"}
            ]
            if not primary:
                counts["verifiedFactWeak"] += 1
                issue("warning", "VerifiedFactWeakSource", path + ".type", "VerifiedFact lacks a retrieved primary source")
        if not isinstance(claim.get("reviewBasis"), (str, type(None))):
            schema_issue(path + ".reviewBasis", "reviewBasis must be string or null")
        if not isinstance(claim.get("scope"), (str, type(None))):
            schema_issue(path + ".scope", "scope must be string or null")

    limitations = parsed.get("limitations")
    if isinstance(limitations, list):
        if len(limitations) > 10:
            schema_issue("$.limitations", "limitations exceeds 10")
        for idx, item in enumerate(limitations):
            if not isinstance(item, str) or len(item) > 300:
                schema_issue(f"$.limitations[{idx}]", "limitation must be <=300 chars")
    outcome = parsed.get("researchOutcome")
    if outcome == "NoUsefulInformation" and claims:
        issue("warning", "NoUsefulWithClaims", "$.researchOutcome", "NoUsefulInformation but claims present")
    if outcome == "Completed" and not claims:
        issue("warning", "CompletedWithoutClaims", "$.researchOutcome", "Completed but no claims")
    if identity in {"Unconfirmed", "Ambiguous", "Mismatch"} and not limitations:
        issue("warning", "MissingLimitations", "$.limitations", "Uncertain identity should be explained in limitations")

    error_count = sum(1 for i in issues if i["severity"] == "error")
    warning_count = sum(1 for i in issues if i["severity"] == "warning")
    summary = (
        f"json=ok; claims={len(claims)}; sources={len(sources)}; "
        f"invalidRefs={counts['invalidSourceRefs']}; unobserved={counts['unobservedSources']}; "
        f"quoteNotFound={counts['quoteNotFound']}; quoteUnverifiable={counts['quoteUnverifiable']}; "
        f"verifiedWeak={counts['verifiedFactWeak']}; metadataMismatch={counts['metadataMismatch']}; "
        f"errors={error_count}; warnings={warning_count}"
    )
    return {
        "mode": mode,
        "jsonParsed": True,
        "fenced": fenced,
        "summary": summary,
        "errorCount": error_count,
        "warningCount": warning_count,
        "counts": counts,
        "issues": issues,
        "parsed": parsed,
    }


def command_verify(args) -> None:
    outputs = sorted((OUT / "model").glob("*.json")) if (OUT / "model").exists() else []
    for path in outputs:
        if args.slug and args.slug not in path.name:
            continue
        record = read_json(path)
        if not record.get("content"):
            print(f"{path.name}: no content")
            continue
        mode = record.get("mode")
        evidence = None
        if mode == "option-b":
            ep = OUT / "evidence" / f"{record.get('slug')}.json"
            if ep.exists():
                evidence = read_json(ep)
        validation = validate_output(record["content"], mode=mode, evidence=evidence, native_record=record if mode and mode.startswith("native") else None)
        write_json(OUT / "validation" / f"{path.stem}.json", validation)
        print(f"{path.name}: {validation.get('summary')}")


def is_peak_utc(when: datetime) -> bool:
    if when.weekday() >= 5:
        return False
    minutes = when.hour * 60 + when.minute
    return (60 <= minutes < 240) or (360 <= minutes < 600)


def command_costs(args) -> None:
    model_files = sorted((OUT / "model").glob("*.json")) if (OUT / "model").exists() else []
    rows = []
    for path in model_files:
        record = read_json(path)
        usage = record.get("usage") or {}
        if "prompt_tokens" in usage:
            hit = usage.get("prompt_cache_hit_tokens") or (usage.get("prompt_tokens_details") or {}).get("cached_tokens") or 0
            miss = usage.get("prompt_cache_miss_tokens") or max(0, (usage.get("prompt_tokens") or 0) - hit)
            out = usage.get("completion_tokens") or 0
        else:
            hit = (usage.get("input_tokens_details") or {}).get("cached_tokens") or usage.get("cache_read_input_tokens") or 0
            miss = max(0, (usage.get("input_tokens") or 0) - hit)
            out = usage.get("output_tokens") or 0
        when = datetime.fromisoformat((record.get("dispatchedAtUtc") or utc_now()).replace("Z", "+00:00"))
        period = "peak" if is_peak_utc(when) else "offpeak"
        prices = PRICES[period]
        cost = (hit * prices["hit"] + miss * prices["miss"] + out * prices["out"]) / 1_000_000
        peak_cost = (hit * PRICES["peak"]["hit"] + miss * PRICES["peak"]["miss"] + out * PRICES["peak"]["out"]) / 1_000_000
        rows.append(
            {
                "file": path.name,
                "mode": record.get("mode"),
                "company": record.get("company"),
                "status": record.get("status"),
                "dispatchedAtUtc": record.get("dispatchedAtUtc"),
                "period": period,
                "input": hit + miss,
                "cacheHit": hit,
                "cacheMiss": miss,
                "output": out,
                "estimatedUsd": round(cost, 6),
                "peakRateEquivalentUsd": round(peak_cost, 6),
            }
        )
    searches = 0
    fetches = 0
    log_path = OUT / "log.jsonl"
    if log_path.exists():
        for line in log_path.read_text(encoding="utf-8").splitlines():
            try:
                entry = json.loads(line)
            except json.JSONDecodeError:
                continue
            if entry.get("call") == "search" and entry.get("billableSuccess"):
                searches += 1
            if entry.get("call") == "fetch" and entry.get("billableSuccess"):
                fetches += 1
    fixed = {"searchSuccesses": searches, "fetchSuccesses": fetches, "estimatedUsd": round((searches + fetches) * SEARCH_FETCH_PER_SUCCESS, 6)}
    model_total = round(sum(r["estimatedUsd"] for r in rows), 6)
    model_peak_total = round(sum(r["peakRateEquivalentUsd"] for r in rows), 6)
    result = {
        "generatedAtUtc": utc_now(),
        "assumptions": "List prices from official Models & Pricing fetched 2026-12-16; estimate only, not an invoice. Search/Fetch $0.75 per 1,000 successful calls. Native server-side search/fetch tool calls are not separately billed (only tokens). Peak hours 01:00-04:00 and 06:00-10:00 UTC weekdays.",
        "modelCalls": rows,
        "fixedCallFees": fixed,
        "totalEstimatedUsd": round(model_total + fixed["estimatedUsd"], 6),
        "totalAtPeakRatesUsd": round(model_peak_total + fixed["estimatedUsd"], 6),
    }
    write_json(OUT / "costs.json", result)
    print(json.dumps(result, ensure_ascii=False, indent=2))


def main() -> None:
    parser = argparse.ArgumentParser(description="JobPilot Phase 7 isolated DeepSeek research probe")
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("preflight", "compat", "search", "fetch", "analyze", "verify", "costs"):
        p = sub.add_parser(name)
        p.add_argument("--force", action="store_true")
        p.add_argument("--slug", default=None)
        if name == "analyze":
            p.add_argument("--max-tokens", type=int, default=3000)
            p.add_argument("--tag", default="")
    p_native = sub.add_parser("native")
    p_native.add_argument("mode", choices=["native-search", "native-read"])
    p_native.add_argument("--slug", required=True)
    p_native.add_argument("--force", action="store_true")
    args = parser.parse_args()
    if args.command == "preflight":
        command_preflight(args)
    elif args.command == "compat":
        command_compat(args)
    elif args.command == "search":
        command_search(args)
    elif args.command == "fetch":
        command_fetch(args)
    elif args.command == "analyze":
        command_analyze(args)
    elif args.command == "verify":
        command_verify(args)
    elif args.command == "costs":
        command_costs(args)
    elif args.command == "native":
        native_call(args.slug, args.mode, args)
    else:
        raise SystemExit("Unknown command")


if __name__ == "__main__":
    main()
