# Phase 5B · Personal matching backend

[HTTP contract](../api/phase-5-personal-matching-contract.md) · [Phase 4 acceptance](../development/phase-4-acceptance.md)

## Eligibility and evidence

Only an enabled owner Search Profile can initiate work. The API resolves Identity ownership and does not accept an owner argument. The worker reads that persisted owner. A candidate requires Explorer's current Active or Candidate rollup and selected application destination, no Ignore and no submitted application. Saved does not disqualify. A corrected NotApplied record is eligible again. Excluded keywords are whole title phrases. There are no strict salary, location, education or commute filters. Personal notes, interview history and account roles never contribute.

Explorer summaries reuse JobLifecycle, ApplicationLinks and listing salary evidence. Recheck before publication and again on reads. A read snapshot filters by owner, fingerprints, expiry and eligibility before ranking, target selection, user filters and paging. Missing or disabled profiles return an empty collection. Job text is loaded in bulk and Explorer summaries in batches of 500, with no per-row SQL. CPU and memory still grow with catalogue size.

## Rules version 2 and career eligibility V2

CareerPolicy classifies each profile/job pair before a final score can be issued. Title phrases work across occupations. Small English role families, action/object phrases and conflicting duty checks provide additional evidence. Ambiguous candidates need independent supporting duties and validated semantic RoleMatch of at least 80 to resolve. A missing target or uncorroborated mention cannot pass. Unresolved and irrelevant rows have no final score, rank or grade. Explorer visibility is unchanged. The career version participates in both numeric and semantic fingerprints.

MatchingOptions validates seven nonnegative integer weights totalling 100. Dimension values range from 0 to 100. Empty preferences are NotApplicable. Unknown evidence and NotApplicable both contribute no weight. YearsOfExperience is nullable and experience stays Unknown without explicit evidence on both sides.

| Dimension | Weight | Calculation |
|---|---:|---|
| Role | 25 | Rule-qualified career or explicit title phrase 100, otherwise phrase in combined text 60, otherwise 0. A dimension alone cannot qualify a job. |
| Skill | 30 | 100 × sum of importance weight × credit / sum of importance weights for distinct evidence. No recognized terms means unknown |
| Salary | 15 | Reliable only, same currency and period. Inclusive overlap 100, proven disjoint 0. An open range needs an endpoint inside the requested bounds or proof of disjointness, otherwise unknown |
| Location | 10 | Explicit preferred city phrase, or state when city is absent, 100. Other free text unknown. No country inference, geocoding or distance |
| Work | 10 | Known arrangement in preference set 100, other known 0 |
| Employment | 5 | Known type in preference set 100, other known 0 |
| Experience | 5 | Explicit single years-of-experience requirement met 100, below 0. Conflicting values and ambiguous ranges remain unknown |

Text uses Unicode NFKC, invariant lower case and collapsed whitespace. Boundaries preserve C#, C++, F#, .NET and Node.js. SkillEvidence combines explicit user terms with a small recognition list, matches longest phrases first and deduplicates canonical terms. SQL Server consumes the nested SQL token. Azure DevOps consumes Azure. Separate mentions can still provide separate evidence.

- Explicit and normalized equivalent matches earn 1. Examples include c sharp/C#, nodejs/Node.js, dotnet/.NET, JS/JavaScript and REST API development/REST APIs/RESTful APIs.
- Related earns 0.5. JavaScript ↔ TypeScript, ASP.NET Core ↔ .NET and SQL Server ↔ PostgreSQL are bidirectional. SQL Server or PostgreSQL → generic SQL or relational databases is one-way. Generic SQL alone does not demonstrate SQL Server. C# and C++, or Java and JavaScript, remain distinct.
- Unevidenced earns 0. A gap describes profile evidence only. Empty evidence leaves the score unknown. No salary conversion or proficiency inference.
- The owner approved full weight for required and unspecified evidence and half for preferred. Explicit mandatory language or leading action verbs such as develop and work with identify duties. Preferred, optional and nice-to-have language identify preferences. Mixed or negated cues stay unspecified. Repeated terms take required over preferred over unspecified. These clause heuristics can miss headings, negation and multilingual requirements.

Role and skill use 40% rule plus 60% validated AI when both exist, otherwise the available value. Other dimensions stay deterministic. Experience commentary is advisory. The backend calculates every total without intermediate display rounding.

- Coverage = sum of known weights / 100. MinimumCoverage defaults to 0.50.
- MatchScore = sum of known score × weight / sum of known weights. Zero available weight gives null. Unscored or low-coverage rows are diagnostic only.
- RankingScore = MatchScore × (0.5 + 0.5 × coverage). Ties use higher coverage, Active first, descending published or first-discovered time, ascending job ID.
- Excellent ≥90, Strong ≥80, Good ≥65, Partial ≥50, otherwise Low. These describe estimated alignment.
- Synthetic example from MatchingPolicyTests: developer with C# and JavaScript, posting mentioning C#, TypeScript and Docker. One exact, one related and one unevidenced give skill 50. All other dimensions at 100 give 85 at full coverage. AI role 50 and skill 100 change those dimensions to 70 and 80, giving 86.5. A lone perfect role has coverage 0.25 and ranking 62.5 and is withheld.

## Privacy and provider boundary

Only Matching:Enabled opts in. The independent named HTTP client reads existing DeepSeek:ApiKey options. It disables redirects, cookies and HTTP client logging. No Fetch enrichment is enabled. Endpoint validation allows only the two HTTPS chat paths on api.deepseek.com. See the [provider's request examples](https://api-docs.deepseek.com/) and [completion reference](https://api-docs.deepseek.com/api/create-chat-completion/). A model alias can change upstream. Bump Prompt or Schema to invalidate a prior serving version.

A fixed system message treats the JSON user message as untrusted. SemanticInput selects only roles, explicit skills (30 each, 100 characters per label), job title (160), a 1,200-character excerpt and numeric experience where relevant. It normalizes labels without requiring vocabulary membership. Whole clauses with requirement cues and profile overlap get priority. Technical terms can also qualify. Obvious contact, address, credential and control patterns are excluded. Detected instruction fragments are cut. A safe diagnostic code identifies filtering or a skipped job. This is heuristic, especially for unlabelled names and unusual languages. Never render model responses as markup.

AnalysisValidator emits bounded diagnostics on BatchResult, with at most 24 issues. Each reports stage, stable code, controlled field path and optionally a request-generated opaque GUID. Unexpected references and field names are never echoed. Accepted counts usable items. Rejected counts the larger of requested and returned item counts minus accepted. Log only these diagnostics and totals. GET responses never contain the issues. A failed attempt stays charged. Use synthetic data to inspect accepted Items and Issues without retaining raw responses.

Defaults are rules-2, semantic-3 and analysis-2. The rule fingerprint remains revision 2. The semantic fingerprint is revision 3 so old prompt results are invalid even if a deployment overrides the prompt label. Semantic reuse still excludes salary. No database change.

The semantic-3 prompt evaluates role and skill independently of years. A supported dimension gets a number including zero for evidenced low fit. Insufficient evidence for one dimension leaves that dimension null. An illustrative unrelated occupation demonstrates numeric role and skill with null experience. The rubric guides model dimensions only. The service calculates the final score and ranking. NoScore still rejects items without a numeric role or skill score.

For nonstreaming chat, require one choice, finish_reason stop and message.role assistant before reading the JSON string in message.content. Reject truncated responses and tool calls. Preserve reported usage even when the item fails. See the [request audit and test evidence](../development/phase-5b-backend.md).

The client requests a JSON object without tools and bounds response bytes at 65,536. One completion, one items array, unique expected references and exact item fields are required. Independent valid results survive malformed siblings. Scores must be null or numbers within range and supported by supplied inputs. Lists allow 12 strings of 120 characters each and summary allows 400. Reject markup, URL indicators, control characters, unexpected fields and matched skills outside the profile. Store only validated analysis. If no usable role or skill score exists, keep deterministic evidence.

## Execution, cache and cost

Single API instance only. MatchingWorker uses a bounded channel and scoped consumers. Capacity 10 includes running work. Concurrency defaults to two workers, each with at most one HTTP request in flight. Admission serializes checks and commits a queued row before returning. A filtered unique index prevents simultaneous unfinished runs per user. Refresh cooldown starts on acceptance. Cancellation is cooperative. On startup with the migration installed, incomplete runs become Interrupted. No replay or scheduled work. Do not overlap processes during deployment.

Routine GET requests never enqueue work. Workers calculate all deterministic results, then select up to 40 supported jobs in preliminary rank order. Hits occupy shortlist slots. Up to five misses per batch. The target defaults to 20. Match progress counts actual eligible candidates, completed deterministic evaluations, cache hits and request reservations. On partial provider failure the final transaction still publishes deterministic results. Failed, cancelled or obsolete runs cannot publish a partial replacement. A fresh profile check before sending and a snapshot at publication protect against stale work. No transaction spans HTTP.

MatchingRuns.AttemptsJson is the ledger. Each reservation appends a UTC instant, submitted count, retry flag and unconfirmed state. A singleton lock protects reading today's committed attempts and saving the next reservation. The lock is released before sending. Update the same attempt with outcome and reported usage. Unconfirmed attempts remain charged even if the process stops before dispatch. Failed requests, partial responses and retries consume capacity. Aggregate token counts are null if any attempt lacks that metric. No pricing assumption.

Asia/Kuala_Lumpur midnight resets the accounting window, using the reservation instant even across midnight. Defaults are 40 analyses per user, 400 global and 80 global requests daily. Shrink batches to remaining capacity. Retry transport, timeout, 408, 429 or 5xx at most once after one second with a new reservation. Authentication, balance and malformed response failures have no retry. Permanent HTTP errors stop further batches. No cross-process budget lock is provided.

JobMatchResults has one row per owner and job, with score checks, a ranking index and run reference. User or job deletion cascades results. Identity deletion nulls run ownership to preserve global usage. Detached runs with operational counts and a profile digest remain inaccessible. Do not delete today's ledger. Assess retention before production.

SHA-256 covers canonical ordered profile preferences, job title, description, experience, location, work, type and scored pay evidence. Algorithm identity includes weights, coverage floor and cache lifetime. Semantic identity separately hashes the allowlisted DTO, model, endpoint, prompt and schema versions. Salary changes require fresh deterministic scoring but can reuse unchanged semantic input. Successful semantic reuse preserves its original expiry. Failures never produce reusable semantic entries. Rule-only results have a normal validity window and can be upgraded on the next explicit run. Changed profiles, inputs or configuration may require refresh. Defaults are seven days and a 30-minute cooldown.

## Provider migrations

SQLite 20261215062038_AddPersonalMatching and PostgreSQL 20261215062042_AddPersonalMatching follow AddPersonalJobs. Only two tables are added. API startup never applies migrations. Use a migrated disposable database for handoff. Existing databases require explicit approval, stopped writers, a verified consistent backup and integrity checks. Never use a live database for provider smoke tests.
