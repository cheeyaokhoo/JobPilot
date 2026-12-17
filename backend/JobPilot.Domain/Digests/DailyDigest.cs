namespace JobPilot.Domain.Digests;

public sealed class DigestPreference
{
    public required string UserId { get; set; }
    public bool Enabled { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class DailyDigest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string UserId { get; set; }
    public DateOnly DigestDate { get; set; }
    public DateTime DiscoveryCutoffAt { get; set; }
    public DateTime GeneratedAt { get; set; }
    public DateTime PublishedAt { get; set; }
    public int JobCount { get; set; }
    public int NewJobCount { get; set; }
    public required string MatchingMode { get; set; }
    public List<DailyDigestItem> Items { get; set; } = [];
}

public sealed class DailyDigestItem
{
    public Guid DailyDigestId { get; set; }
    public Guid JobId { get; set; }
    public int Rank { get; set; }
    public bool IsNew { get; set; }
    public required string SnapshotJson { get; set; }
}

public sealed class DailyDigestRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string UserId { get; set; }
    public DateOnly DigestDate { get; set; }
    public Guid PreferenceVersion { get; set; }
    public required string ProfileFingerprint { get; set; }
    public required string Trigger { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? PreparedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string Status { get; set; } = "Preparing";
    public string? FailureCode { get; set; }
    public string? FallbackReason { get; set; }
    public string? PreparedJson { get; set; }
}
