# Personal matching · /api/v1

All six routes require the Identity cookie. Ownership comes solely from the principal, including Admin. Private, no-store. POST has no body and requires X-XSRF-TOKEN from /security/csrf-token. No GET sends AI requests.

| Method | Path | Response |
|---|---|---|
| POST | /matching/runs | 202 Run, poll by id |
| GET | /matching/runs/latest | 200 Run |
| GET | /matching/runs/{runId:guid} | 200 Run |
| POST | /matching/runs/{runId:guid}/cancel | 202 Run, cooperative |
| GET | /recommendations | 200 {items: Recommendation[], pagination: Explorer Pagination} |
| GET | /recommendations/{jobId:guid} | 200 Recommendation |

401 unauthenticated, 400 invalid filters or token, 404 missing, inaccessible or no longer recommended. Problem titles for POST include 409 ProfileRequired (missing or disabled), AlreadyActive or Finished, 429 Cooldown (default 30 minutes from acceptance) or QueueFull. Poll until terminal. A disconnected caller does not cancel work.

Run fields: id, status (Queued, Running, Succeeded, PartialFailure, Failed, Interrupted, Cancelled), requestedAt, startedAt?, completedAt?, candidateCount, analysedCount, recommendedCount, cacheHitCount, aiAnalysisAttemptCount, aiRequestCount, retries, failedRequests, inputTokens?, outputTokens?, errorSummary?. Counts reflect completed work and reserved attempts. Unknown usage is null. All dates UTC.

Filters: q (trimmed literal title, company or description, max 200), grade (Excellent, Strong, Good, Partial, Low), minScore (0–100), mode (RuleOnly, Hybrid), page (positive, default 1), pageSize (1–100, default 20). Ranking descending then coverage, Active before Candidate, newest publication or discovery, ascending job ID. The top target (default 20) defines the collection before filters.

Recommendation fields: job (Phase 3 JobItem including current personal state and application eligibility), matchScore, rankingScore, evidenceCoverage (0–1), matchGrade, analysisMode, breakdown [{name,weight,rule?,ai?,score?,state}], matchedSkills, relatedSkills, missingSkills (requirements not evidenced by this profile), unknownRequirements, strengths, concerns, summary, evaluatedAt, expiresAt, freshness (Current). Render all strings as text. Scores are alignment estimates. Use Phase 4 actions for tracking.

Only current eligible, sufficiently covered, unexpired results matching the current profile, job and configuration are returned. Refresh explicitly after changes. A prior valid set remains available during computation. See [scoring and operations](../architecture/phase-5-personal-matching.md).

The response shape is unchanged. Rule-based matchedSkills includes normalized equivalents. relatedSkills describes supporting evidence without asserting proficiency. The skill dimension counts explicitly preferred terms at half weight. Other terms retain full weight. Unknown experience stays null. PartialFailure may include a coarse InvalidItems or InvalidResponse summary. Detailed validation issues and field paths stay internal. Refresh after the scoring revision to repopulate recommendations.
