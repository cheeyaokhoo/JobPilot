-- Owner inspection only. Run in a new PostgreSQL session.
BEGIN READ ONLY;
SET LOCAL statement_timeout = '15s';
SET LOCAL TIME ZONE 'Asia/Kuala_Lumpur';
SELECT "SlotUtc", "ClaimedUtc", "FinishedUtc", "Status", "Eligible", "Skipped"
FROM "DiscoveryScheduleSlots" ORDER BY "SlotUtc" DESC LIMIT 14;

SELECT r."Id", s."Code", r."StartedAt", r."CompletedAt", r."Status",
       r."JobsDiscovered", r."JobsCreated", r."JobsUpdated", r."DuplicatesDetected",
       r."JobsSkipped", r."ErrorCount", r."RequestCount", r."IncrementalSkipCount"
FROM "DiscoveryRuns" r JOIN "JobSources" s ON s."Id" = r."JobSourceId"
ORDER BY r."StartedAt" DESC LIMIT 50;

SELECT (SELECT count(*) FROM "Jobs") AS jobs, count(*) AS listings,
       count(DISTINCT "JobId") AS listed_jobs,
       max(length("DiscoveryChannelJobId")) AS longest_channel_id
FROM "JobSourceListings";

-- Listing evidence presence, not proof of a routable destination.
SELECT s."Code", count(*) AS listings, count(DISTINCT l."JobId") AS jobs,
       count(l."WorkplaceEvidenceJson") AS with_evidence,
       round(100.0 * count(l."WorkplaceEvidenceJson") / count(*), 2) AS evidence_pct,
       count(*) FILTER (WHERE l."WorkplaceEvidenceJson"::jsonb->>'Conflict' = 'true') AS conflicts
FROM "JobSourceListings" l JOIN "JobSources" s ON s."Id" = l."JobSourceId"
GROUP BY s."Code" ORDER BY 1;

SELECT "DigestDate", "Status", "FailureCode", "FallbackReason", count(*) AS attempts
FROM "DailyDigestRuns" WHERE "DigestDate" >= CURRENT_DATE - 7 GROUP BY 1,2,3,4 ORDER BY 1 DESC;
-- Aggregate dimension values only. No user, job, profile or text fields.
SELECT d."DigestDate", dim->>'Name' AS dimension, dim->>'Weight' AS weight,
       dim->>'Rule' AS rule_value, dim->>'State' AS state, count(*) AS items
FROM "DailyDigests" d JOIN "DailyDigestItems" i ON i."DailyDigestId" = d."Id"
CROSS JOIN LATERAL jsonb_array_elements(i."SnapshotJson"::jsonb->'Breakdown') dim
WHERE d."DigestDate" >= CURRENT_DATE - 7
  AND round((i."SnapshotJson"::jsonb->>'MatchScore')::numeric) = 88
  AND (i."SnapshotJson"::jsonb->>'EvidenceCoverage')::numeric = 0.85
  AND i."SnapshotJson"::jsonb->>'AnalysisMode' = 'RuleOnly'
GROUP BY 1,2,3,4,5 ORDER BY 1 DESC,2;
ROLLBACK;
