namespace JobPilot.Domain.Matching;

public enum RunState { Queued, Running, Succeeded, PartialFailure, Failed, Cancelled, Interrupted }

public sealed class MatchingRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? UserId { get; set; }
    public RunState Status { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string ProfileFingerprint { get; set; } = "";
    public string AlgorithmVersion { get; set; } = "";
    public int CandidateCount { get; set; }
    public int AnalysedCount { get; set; }
    public int RecommendedCount { get; set; }
    public int CacheHitCount { get; set; }
    public string AttemptsJson { get; set; } = "[]";
    public DateTime? LastAttemptAt { get; set; }
    public string? ErrorSummary { get; set; }
}

public sealed class JobMatchResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string UserId { get; set; }
    public Guid JobId { get; set; }
    public Guid RunId { get; set; }
    public double? FinalScore { get; set; }
    public double? RankingScore { get; set; }
    public double EvidenceCoverage { get; set; }
    public string ScoreBreakdownJson { get; set; } = "";
    public string? AnalysisJson { get; set; }
    public string ProfileFingerprint { get; set; } = "";
    public string JobFingerprint { get; set; } = "";
    public string SemanticFingerprint { get; set; } = "";
    public string AlgorithmVersion { get; set; } = "";
    public DateTime EvaluatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
